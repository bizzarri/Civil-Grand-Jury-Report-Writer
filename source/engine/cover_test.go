package main

import (
	"bytes"
	"image"
	"image/jpeg"
	"image/png"
	"strings"
	"testing"
)

func TestCoverImageExport(t *testing.T) {
	tpl, d := fixture(t)
	for _, format := range []string{"png", "jpeg"} {
		t.Run(format, func(t *testing.T) {
			var imageBytes bytes.Buffer
			picture := image.NewRGBA(image.Rect(0, 0, 1200, 600))
			var err error
			if format == "png" {
				err = png.Encode(&imageBytes, picture)
			} else {
				err = jpeg.Encode(&imageBytes, picture, nil)
			}
			if err != nil {
				t.Fatal(err)
			}
			d.CoverImage = &CoverImage{Name: "fixture." + format, Data: imageBytes.Bytes(), Alt: `A "map" & key`}
			for _, confidential := range []bool{false, true} {
				result, err := tpl.exportReport(d, confidential)
				if err != nil {
					t.Fatal(err)
				}
				pkg := parts(t, result)
				path := "media/report-cover." + format
				if !bytes.Equal(pkg["word/"+path], imageBytes.Bytes()) ||
					!strings.Contains(string(pkg["word/_rels/document.xml.rels"]), `Target="`+path+`"`) ||
					!strings.Contains(string(pkg["[Content_Types].xml"]), `ContentType="image/`+format+`"`) {
					t.Fatal("cover image package parts are incomplete")
				}
				document := string(pkg["word/document.xml"])
				drawing := strings.Index(document, "<wp:inline")
				subtitle := strings.Index(document, `w:val="Subtitle"`)
				if drawing < 0 || subtitle < drawing || !strings.Contains(document, `r:embed="`+coverRelID+`"`) ||
					!strings.Contains(document, `descr="A &#34;map&#34; &amp; key"`) ||
					!strings.Contains(document, `<wp:extent cx="3657600" cy="1828800"/>`) {
					t.Fatal("cover placement, alt text or aspect ratio changed")
				}
			}
			d.CoverImage.Alt = ""
			if _, err := tpl.export(d); err == nil {
				t.Fatal("export accepted an unlabeled cover")
			}
			d.CoverImage.Decorative = true
			result, err := tpl.export(d)
			if err != nil {
				t.Fatal(err)
			}
			if !bytes.Contains(parts(t, result)["word/document.xml"], []byte("<adec:decorative")) {
				t.Fatal("Word was not told the cover is decorative")
			}
		})
	}
}
