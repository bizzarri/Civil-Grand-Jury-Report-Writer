"""Prepare a tagged Word PDF locally for review in Acrobat Pro."""

from copy import copy
import json
import re
import sys
from xml.dom import Node, minidom
from xml.etree import ElementTree
from zipfile import ZipFile

from pypdf import PdfWriter
from pypdf.generic import (
    ArrayObject, BooleanObject, ContentStream, DecodedStreamObject, DictionaryObject,
    NameObject, NumberObject, TextStringObject,
)

DC = "http://purl.org/dc/elements/1.1/"
XML = "http://www.w3.org/XML/1998/namespace"
UA = "http://www.aiim.org/pdfua/ns/id/"
RDF = "http://www.w3.org/1999/02/22-rdf-syntax-ns#"
GENERIC_LINKS = {"click here", "here", "read more", "more", "learn more", "link"}
TEXT_OPERATORS = {b"Tj", b"TJ", b"'", b'"'}


class ReviewError(Exception):
    pass


def read_word_title(report):
    with ZipFile(report) as package:
        try:
            core_properties = package.read("docProps/core.xml")
        except KeyError:
            return ""
    return ElementTree.fromstring(core_properties).findtext(f"{{{DC}}}title", "").strip()


def text_content(element):
    return "".join(
        child.data for child in element.childNodes
        if child.nodeType in (Node.TEXT_NODE, Node.CDATA_SECTION_NODE)
    ).strip()


def set_document_title(writer, doc, rdf, word_title):
    descriptions = [
        node for node in rdf.getElementsByTagNameNS(RDF, "Description")
        if node.parentNode is rdf and node.getAttributeNS(RDF, "about") == ""
    ]
    title_elements = [
        child for description in descriptions for child in description.childNodes
        if child.namespaceURI == DC and child.localName == "title"
    ]
    titles = {}
    for element in title_elements:
        for item in element.getElementsByTagNameNS(RDF, "li"):
            language = item.getAttributeNS(XML, "lang")
            value = text_content(item)
            if language and value:
                titles.setdefault(language, value)
        value = text_content(element)
        if value:
            titles.setdefault("x-default", value)
    for description in descriptions:
        value = description.getAttributeNS(DC, "title").strip()
        if value:
            titles.setdefault("x-default", value)

    info_title = (writer.metadata or {}).get("/Title", "")
    if not isinstance(info_title, str):
        info_title = ""
    title = word_title or titles.get("x-default") or info_title.strip() or next(iter(titles.values()), "")
    if not title:
        raise ReviewError(
            "The report needs a document title. In Word, go to File → Info, enter a Title, "
            "save the report, and try again."
        )

    writer.add_metadata({"/Title": title})
    preferences = writer.viewer_preferences
    if preferences is None:
        preferences = writer.create_viewer_preferences()
    preferences[NameObject("/DisplayDocTitle")] = BooleanObject(True)

    for element in title_elements:
        element.parentNode.removeChild(element)
    for description in descriptions:
        if description.hasAttributeNS(DC, "title"):
            description.removeAttributeNS(DC, "title")

    if descriptions:
        description = descriptions[0]
    else:
        description = doc.createElementNS(RDF, "rdf:Description")
        description.setAttribute("xmlns:rdf", RDF)
        description.setAttributeNS(RDF, "rdf:about", "")
        rdf.appendChild(description)
    element = doc.createElementNS(DC, "dc:title")
    element.setAttribute("xmlns:dc", DC)
    description.appendChild(element)
    alternative = doc.createElementNS(RDF, "rdf:Alt")
    alternative.setAttribute("xmlns:rdf", RDF)
    element.appendChild(alternative)
    titles.pop("x-default", None)
    for language, value in {"x-default": title, **titles}.items():
        item = doc.createElementNS(RDF, "rdf:li")
        item.setAttributeNS(XML, "xml:lang", language)
        item.appendChild(doc.createTextNode(value))
        alternative.appendChild(item)


def set_review_metadata(writer, word_title):
    source = writer.root_object.get("/Metadata")
    if source is None:
        doc = minidom.parseString(
            f'<x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="{RDF}"/></x:xmpmeta>'
        )
    else:
        doc = minidom.parseString(source.get_object().get_data())
    rdf, = doc.getElementsByTagNameNS(RDF, "RDF")
    declarations = [text_content(node) for node in doc.getElementsByTagNameNS(UA, "part")]
    for description in doc.getElementsByTagNameNS(RDF, "Description"):
        if description.hasAttributeNS(UA, "part"):
            declarations.append(description.getAttributeNS(UA, "part").strip())
    if declarations and declarations != ["1"]:
        raise ReviewError("The exported file already declares a conflicting PDF/UA version.")
    if not declarations:
        description = doc.createElementNS(RDF, "rdf:Description")
        description.setAttribute("xmlns:rdf", RDF)
        description.setAttributeNS(RDF, "rdf:about", "")
        description.setAttribute("xmlns:pdfuaid", UA)
        part = doc.createElementNS(UA, "pdfuaid:part")
        part.appendChild(doc.createTextNode("1"))
        description.appendChild(part)
        rdf.appendChild(description)

    set_document_title(writer, doc, rdf, word_title)
    stream = DecodedStreamObject()
    # XML declarations are not part of an embedded XMP packet.
    # Serialize the RDF wrapper without minidom's document-level declaration.
    packet = (
        '<?xpacket begin="\ufeff" id="W5M0MpCehiHzreSzNTczkc9d"?>\n'
        + doc.documentElement.toxml()
        + '\n<?xpacket end="w"?>'
    )
    stream.set_data(packet.encode("utf-8"))
    stream[NameObject("/Type")] = NameObject("/Metadata")
    stream[NameObject("/Subtype")] = NameObject("/XML")
    writer.root_object[NameObject("/Metadata")] = writer._add_object(stream)


def number_tree(node):
    numbers = node.get("/Nums", [])
    for index in range(0, len(numbers), 2):
        yield int(numbers[index]), numbers[index + 1]
    for child in node.get("/Kids", []):
        yield from number_tree(child.get_object())


def marked_ids(node, page_ref, inherited_page, depth=0):
    if depth > 32:
        raise ReviewError("The PDF has a damaged link tag.")
    node = node.get_object()
    if isinstance(node, NumberObject):
        if inherited_page == page_ref:
            yield int(node)
    elif isinstance(node, ArrayObject):
        for child in node:
            yield from marked_ids(child, page_ref, inherited_page, depth + 1)
    elif isinstance(node, DictionaryObject):
        if "/Pg" in node:
            inherited_page = node.raw_get("/Pg")
        if "/MCID" in node and "/Stm" not in node and inherited_page == page_ref:
            yield int(node["/MCID"])
        if "/K" in node:
            yield from marked_ids(node["/K"], page_ref, inherited_page, depth + 1)


def link_caption(page, tag, operations):
    ids = set(marked_ids(tag, page.indirect_reference, page.indirect_reference))
    if not ids:
        return ""
    selected = []
    stack = []
    for args, op in operations:
        if op == b"BDC":
            properties = args[1]
            stack.append(isinstance(properties, DictionaryObject) and properties.get("/MCID") in ids)
        elif op == b"BMC":
            stack.append(False)
        elif op == b"EMC":
            stack.pop()
        if op in TEXT_OPERATORS and not any(stack):
            continue
        # Word's links are text marked on the page. Exclude unscoped XObjects.
        if op == b"Do":
            continue
        selected.append((args, op))
    isolated = ContentStream(None, page.pdf)
    isolated.operations = selected
    extraction_page = copy(page)
    extraction_page[NameObject("/Contents")] = isolated
    return " ".join(extraction_page.extract_text().split())


def useful_text(value):
    if not isinstance(value, str):
        return ""
    value = " ".join(value.split())
    return value if value.casefold().strip(".!?") not in GENERIC_LINKS else ""


def fill_link_contents(writer):
    tree = writer.root_object.get("/StructTreeRoot")
    if tree is None:
        raise ReviewError("Word exported a PDF without document tags. Ask the reviewer to check the Word export.")
    parent_tree = tree.get_object().get("/ParentTree")
    parents = dict(number_tree(parent_tree.get_object())) if parent_tree else {}
    link_pages = set()
    for number, page in enumerate(writer.pages, start=1):
        operations = None
        for reference in page.get("/Annots", []):
            annotation = reference.get_object()
            if annotation.get("/Subtype") != "/Link" or useful_text(annotation.get("/Contents")):
                continue
            parent = parents.get(annotation.get("/StructParent"))
            tag = parent.get_object() if parent is not None else None
            caption = ""
            if isinstance(tag, DictionaryObject):
                caption = useful_text(tag.get("/Alt")) or useful_text(tag.get("/ActualText"))
                if not caption:
                    if operations is None:
                        operations = ContentStream(page.get_contents(), writer).operations
                    caption = useful_text(link_caption(page, tag, operations))
            if not caption:
                action = annotation.get("/A")
                if action:
                    action = action.get_object()
                    if action.get("/S") == "/URI":
                        uri = useful_text(action.get("/URI"))
                        if re.match(r"^(https?://|mailto:)", uri, re.IGNORECASE):
                            caption = uri
            if not caption:
                link_pages.add(number)
                continue
            annotation[NameObject("/Contents")] = TextStringObject(caption)
    return sorted(link_pages)


def check_figures_and_tables(writer):
    root = writer.root_object["/StructTreeRoot"]
    role_map = root.get("/RoleMap", DictionaryObject()).get_object()
    class_map = root.get("/ClassMap", DictionaryObject()).get_object()
    page_numbers = {page.indirect_reference: index for index, page in enumerate(writer.pages, 1)}
    findings = {}

    def role(tag):
        name = tag.get("/S")
        seen = set()
        while name in role_map and name not in seen:
            seen.add(name)
            name = role_map[name]
        return name

    def children(tag):
        for item in objects(tag.get("/K")):
            if not isinstance(item, DictionaryObject):
                continue
            if "/S" in item:
                yield item
            elif item.get("/Type") == "/StructElem":
                raise ReviewError("Word exported a damaged PDF structure tag.")

    def table_attrs(cell):
        attrs = objects(cell.get("/A"))
        for name in objects(cell.get("/C")):
            if isinstance(name, NameObject):
                attrs.extend(objects(class_map.get(name)))
        return [item for item in attrs
                if isinstance(item, DictionaryObject) and item.get("/O") == "/Table"]

    def identify_pages(tag, inherited_page, depth):
        if depth > 128:
            raise ReviewError("Word exported a PDF with tags nested too deeply to review.")
        page = tag.raw_get("/Pg") if "/Pg" in tag else inherited_page
        pages = {page_numbers[page]} if page in page_numbers else set()
        for item in objects(tag.get("/K")):
            if isinstance(item, DictionaryObject):
                pages.update(identify_pages(item, page, depth + 1))
        return pages

    def flag(message, tag, page):
        pages = identify_pages(tag, page, 0)
        findings.setdefault(message, set()).update(pages or {None})

    def check_table(table, page):
        rows = []
        regular = True
        for member in children(table):
            if role(member) in ("/THead", "/TBody", "/TFoot"):
                rows.extend(children(member))
            elif role(member) == "/TR":
                rows.append(member)
            elif role(member) != "/Caption":
                regular = False
        if not rows or any(role(row) != "/TR" for row in rows):
            flag("Check table structure and header rows", table, page)
            return
        cells_by_row = [list(children(row)) for row in rows]
        headers = [cell for row in cells_by_row for cell in row if role(cell) == "/TH"]
        if not headers:
            flag("Mark the table header row in Word and check its PDF tags", table, page)
            return

        attrs_by_cell = {id(cell): table_attrs(cell) for row in cells_by_row for cell in row}
        all_attrs = [attr for attrs in attrs_by_cell.values() for attr in attrs]
        referenced_ids = {entry for attr in all_attrs for entry in objects(attr.get("/Headers"))
                          if isinstance(entry, (str, bytes)) and entry}
        inferred_scopes = {}
        width = len(cells_by_row[0])
        if (regular and len(rows) > 1 and width > 0
                and all(len(row) == width for row in cells_by_row)
                and all("/Headers" not in attr and attr.get("/RowSpan", 1) == 1
                        and attr.get("/ColSpan", 1) == 1 for attr in all_attrs)):
            top, *body = cells_by_row
            # Word marks a first-column label as TH when the table has row headers.
            # A labeled corner above those labels can itself be a column header.
            row_headers = (width > 1 and all(role(row[0]) == "/TH" for row in body)
                           and all(role(cell) == "/TD" for row in body for cell in row[1:]))
            column_headers = all(role(cell) == "/TH" for cell in top)
            if row_headers and all(role(cell) == "/TH" for cell in top[1:]) and role(top[0]) in ("/TH", "/TD"):
                inferred_scopes.update((id(cell), "/Column") for cell in top if role(cell) == "/TH")
                inferred_scopes.update((id(row[0]), "/Row") for row in body)
            elif column_headers and all(role(cell) == "/TD" for row in body for cell in row):
                inferred_scopes.update((id(cell), "/Column") for cell in top)

        # Existing author-defined scopes take precedence, including in tables whose
        # header arrangement resembles one of the layouts above.
        if any("/Scope" in attr and attr["/Scope"] != inferred_scopes.get(cell_id)
               for cell_id, attrs in attrs_by_cell.items() for attr in attrs):
            inferred_scopes.clear()

        unresolved = False
        for header in headers:
            attrs = attrs_by_cell[id(header)]
            scopes = {attr.get("/Scope") for attr in attrs if "/Scope" in attr}
            if len(scopes) == 1 and scopes <= {"/Row", "/Column", "/Both"}:
                continue
            if header.get("/ID") in referenced_ids:
                continue
            scope = inferred_scopes.get(id(header))
            if not scope:
                unresolved = True
                continue
            # Copy direct attributes before changing them. Multiple cells can share the
            # same attribute dictionary but need different scopes.
            existing = objects(header.get("/A"))
            table_indices = [index for index, attr in enumerate(existing)
                             if isinstance(attr, DictionaryObject) and attr.get("/O") == "/Table"]
            if len(table_indices) == 1:
                index = table_indices[0]
                updated = DictionaryObject(existing[index])
                updated[NameObject("/Scope")] = NameObject(scope)
                existing[index] = updated
            else:
                existing.append(DictionaryObject({
                    NameObject("/O"): NameObject("/Table"),
                    NameObject("/Scope"): NameObject(scope),
                }))
            header[NameObject("/A")] = existing[0] if len(existing) == 1 else ArrayObject(existing)
        if unresolved:
            flag("Check which table headers apply to each data cell", table, page)

    def walk(tag, page=None, depth=0):
        if depth > 128:
            raise ReviewError("Word exported a PDF with tags nested too deeply to review.")
        if "/Pg" in tag:
            page = tag.raw_get("/Pg")
        name = role(tag)
        if name == "/Figure" and not any(
                isinstance(tag.get(key), str) and tag[key].strip() for key in ("/Alt", "/ActualText")):
            flag("Add alt text to informative images or mark decorative images in Word", tag, page)
        elif name == "/Table":
            check_table(tag, page)
        for child in children(tag):
            walk(child, page, depth + 1)

    walk(root)
    messages = []
    for message, numbers in sorted(findings.items()):
        pages = sorted(number for number in numbers if number is not None)
        label = "PDF page " if len(pages) == 1 else "PDF pages "
        location = " (" + label + ", ".join(map(str, pages)) + ")" if pages else ""
        if pages and None in numbers:
            location += " and elsewhere in the PDF"
        messages.append(message + location + ".")
    return messages


def objects(value):
    if value is None:
        return []
    value = value.get_object()
    return [item.get_object() for item in value] if isinstance(value, ArrayObject) else [value]


def prepare(source, candidate, word_title=""):
    writer = PdfWriter(clone_from=source)
    link_pages = fill_link_contents(writer)
    content_notes = check_figures_and_tables(writer)
    set_review_metadata(writer, word_title)
    writer.write(candidate)
    return link_pages, content_notes


def publication_word_copy(source, destination):
    # Word anchors our repeating VML WordArt in the footer. Only matching shapes are removed.
    vml = "urn:schemas-microsoft-com:vml"
    label = "CONFIDENTIAL DRAFT"
    with ZipFile(source) as report, ZipFile(destination, "w") as copy_file:
        for part in report.infolist():
            data = report.read(part)
            if re.fullmatch(r"word/(?:header|footer)\d*\.xml", part.filename):
                xml = minidom.parseString(data)
                changed = False
                for shape in list(xml.getElementsByTagNameNS(vml, "shape")):
                    text_paths = shape.getElementsByTagNameNS(vml, "textpath")
                    matches_label = any(node.getAttribute("string").strip() == label for node in text_paths)
                    style = shape.getAttribute("style").replace(" ", "").lower()
                    is_draft_mark = (
                        shape.getAttribute("id") == "ReportConfidentialDraft"
                        or shape.getAttribute("type") == "#ReportDraftText"
                        or all(value in style for value in ("width:440pt", "height:65pt", "rotation:315"))
                    )
                    if matches_label and is_draft_mark:
                        shape.parentNode.removeChild(shape)
                        changed = True
                # If Word rewrote the shape into an unrecognized object, send it back for review.
                if label in " ".join(xml.documentElement.toxml().upper().split()):
                    raise ReviewError(
                        "The Word report still contains a confidential draft mark in a header or footer "
                        "that could not be removed automatically. Ask the reviewer to check it in Word."
                    )
                if changed:
                    data = xml.documentElement.toxml().encode("utf-8")
            copy_file.writestr(part, data)


def main():
    try:
        source, candidate, report = sys.argv[1:]
        if source == "--publication-word-copy":
            publication_word_copy(candidate, report)
            link_pages, content_notes = [], []
        else:
            link_pages, content_notes = prepare(source, candidate, read_word_title(report))
    except ReviewError as exc:
        result = {"ok": False, "message": str(exc)}
    except Exception:
        result = {"ok": False, "message": "The report could not be prepared. Ask the reviewer to check the Word file."}
    else:
        result = {"ok": True, "linkPages": link_pages, "contentNotes": content_notes}
    print(json.dumps(result))
    return 0 if result["ok"] else 1


if __name__ == "__main__":
    sys.exit(main())
