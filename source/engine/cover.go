package main

import (
	"bytes"
	"errors"
	"fmt"
	"image"
	_ "image/jpeg"
	_ "image/png"
	"strings"
)

const (
	maxCoverBytes = 2 << 20
	coverRelID    = "rIdReportCoverImage"
)

type CoverImage struct {
	Name       string `json:"name"`
	Data       []byte `json:"data"`
	Alt        string `json:"alt"`
	Decorative bool   `json:"decorative"`
}

func (cover *CoverImage) config() (image.Config, string, error) {
	if len(cover.Data) == 0 || len(cover.Data) > maxCoverBytes {
		return image.Config{}, "", errors.New("choose a PNG or JPEG cover image up to 2 MB")
	}
	cfg, format, err := image.DecodeConfig(bytes.NewReader(cover.Data))
	if err != nil || cfg.Width <= 0 || cfg.Height <= 0 {
		return image.Config{}, "", errors.New("the cover image must be a readable PNG or JPEG")
	}
	if cfg.Width > 4096 || cfg.Height > 4096 {
		return image.Config{}, "", errors.New("resize the cover image to at most 4096 pixels on each side")
	}
	return cfg, format, nil
}

func (cover *CoverImage) checkFile() (image.Config, string, error) {
	cfg, format, err := cover.config()
	if err == nil {
		if _, _, decodeErr := image.Decode(bytes.NewReader(cover.Data)); decodeErr != nil {
			err = errors.New("the cover image is damaged; choose another PNG or JPEG")
		}
	}
	return cfg, format, err
}

func (cover *CoverImage) paragraph(cfg image.Config) string {
	const emuPerInch = 914400
	// Keep the image within the cover text width and leave room for the title.
	width := min(cfg.Width*(emuPerInch/96), 6*emuPerInch, int(2*emuPerInch*int64(cfg.Width)/int64(cfg.Height)))
	height := max(1, int(int64(width)*int64(cfg.Height)/int64(cfg.Width)))
	var properties string
	if cover.Decorative {
		properties = `<a:extLst><a:ext uri="{C183D7F6-B498-43B3-948B-1728B52AA6E4}"><adec:decorative xmlns:adec="http://schemas.microsoft.com/office/drawing/2017/decorative" val="1"/></a:ext></a:extLst>`
	}
	alt := strings.TrimSpace(cover.Alt)
	if cover.Decorative {
		alt = ""
	}
	return fmt.Sprintf(`<w:p><w:pPr><w:keepNext/><w:spacing w:after="120"/><w:jc w:val="center"/></w:pPr>
<w:r><w:drawing><wp:inline distT="0" distB="0" distL="0" distR="0"
 xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main"
 xmlns:pic="http://schemas.openxmlformats.org/drawingml/2006/picture">
<wp:extent cx="%[1]d" cy="%[2]d"/>
<wp:docPr id="100" name="Cover image" descr="%[3]s">%[4]s</wp:docPr>
<wp:cNvGraphicFramePr><a:graphicFrameLocks noChangeAspect="1"/></wp:cNvGraphicFramePr>
<a:graphic><a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/picture">
<pic:pic><pic:nvPicPr><pic:cNvPr id="0" name="Cover image"/><pic:cNvPicPr/></pic:nvPicPr>
<pic:blipFill><a:blip r:embed="%[5]s"/><a:stretch><a:fillRect/></a:stretch></pic:blipFill>
<pic:spPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="%[1]d" cy="%[2]d"/></a:xfrm>
<a:prstGeom prst="rect"><a:avLst/></a:prstGeom></pic:spPr></pic:pic>
</a:graphicData></a:graphic></wp:inline></w:drawing></w:r></w:p>`, width, height, esc(alt), properties, coverRelID)
}
