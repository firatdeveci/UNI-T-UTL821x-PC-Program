using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;

namespace UniLoad
{
    // Streams the existing recording into a standard XLSX package. No Excel install
    // or in-memory copy of a long acquisition is required.
    internal static class SpreadsheetExport
    {
        private const string SheetNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private const string RelNs = "http://schemas.openxmlformats.org/package/2006/relationships";
        private const string OfficeRelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private const string TypeNs = "http://schemas.openxmlformats.org/package/2006/content-types";
        public static void Save(string path, string spool, int channels)
        {
            string destination = Path.GetFullPath(path);
            string temporary = Path.Combine(Path.GetDirectoryName(destination), ".UniLoad-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (FileStream file = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite))
                using (ZipArchive zip = new ZipArchive(file, ZipArchiveMode.Create))
                {
                    Part(zip, "[Content_Types].xml", w =>
                    {
                        w.WriteStartElement("Types", TypeNs);
                        Empty(w, "Default", TypeNs, "Extension", "rels", "ContentType", "application/vnd.openxmlformats-package.relationships+xml");
                        Empty(w, "Default", TypeNs, "Extension", "xml", "ContentType", "application/xml");
                        Empty(w, "Override", TypeNs, "PartName", "/xl/workbook.xml", "ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml");
                        Empty(w, "Override", TypeNs, "PartName", "/xl/styles.xml", "ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml");
                        for (int ch = 1; ch <= channels; ch++)
                            Empty(w, "Override", TypeNs, "PartName", "/xl/worksheets/sheet" + ch + ".xml", "ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml");
                        w.WriteEndElement();
                    });
                    Part(zip, "_rels/.rels", w =>
                    {
                        w.WriteStartElement("Relationships", RelNs);
                        Empty(w, "Relationship", RelNs, "Id", "rId1", "Type", OfficeRelNs + "/officeDocument", "Target", "xl/workbook.xml");
                        w.WriteEndElement();
                    });
                    Part(zip, "xl/workbook.xml", w =>
                    {
                        w.WriteStartElement("workbook", SheetNs); w.WriteAttributeString("xmlns", "r", null, OfficeRelNs);
                        w.WriteStartElement("sheets", SheetNs);
                        for (int ch = 1; ch <= channels; ch++)
                        {
                            w.WriteStartElement("sheet", SheetNs); w.WriteAttributeString("name", "CH" + ch); w.WriteAttributeString("sheetId", ch.ToString(CultureInfo.InvariantCulture));
                            w.WriteAttributeString("r", "id", OfficeRelNs, "rId" + ch); w.WriteEndElement();
                        }
                        w.WriteEndElement(); w.WriteEndElement();
                    });
                    Part(zip, "xl/_rels/workbook.xml.rels", w =>
                    {
                        w.WriteStartElement("Relationships", RelNs);
                        for (int ch = 1; ch <= channels; ch++) Empty(w, "Relationship", RelNs, "Id", "rId" + ch, "Type", OfficeRelNs + "/worksheet", "Target", "worksheets/sheet" + ch + ".xml");
                        Empty(w, "Relationship", RelNs, "Id", "rId" + (channels + 1), "Type", OfficeRelNs + "/styles", "Target", "styles.xml");
                        w.WriteEndElement();
                    });
                    Part(zip, "xl/styles.xml", Styles);
                    for (int ch = 1; ch <= channels; ch++)
                    {
                        int selected = ch;
                        Part(zip, "xl/worksheets/sheet" + ch + ".xml", w => Worksheet(w, spool, selected, channels));
                    }
                }
                File.Copy(temporary, destination, true);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        private static void Part(ZipArchive zip, string name, Action<XmlWriter> write)
        {
            using (Stream stream = zip.CreateEntry(name, CompressionLevel.Optimal).Open())
            using (XmlWriter writer = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new UTF8Encoding(false), CloseOutput = false }))
            { writer.WriteStartDocument(); write(writer); writer.WriteEndDocument(); }
        }
        private static void Empty(XmlWriter w, string name, string ns, params string[] attributes)
        {
            w.WriteStartElement(name, ns);
            for (int i = 0; i < attributes.Length; i += 2) w.WriteAttributeString(attributes[i], attributes[i + 1]);
            w.WriteEndElement();
        }
        private static void Styles(XmlWriter w)
        {
            w.WriteStartElement("styleSheet", SheetNs);
            w.WriteStartElement("numFmts", SheetNs); w.WriteAttributeString("count", "3");
            Empty(w, "numFmt", SheetNs, "numFmtId", "164", "formatCode", "0.000");
            Empty(w, "numFmt", SheetNs, "numFmtId", "165", "formatCode", "0.000000");
            Empty(w, "numFmt", SheetNs, "numFmtId", "166", "formatCode", "0.0"); w.WriteEndElement();
            w.WriteStartElement("fonts", SheetNs); w.WriteAttributeString("count", "2");
            for (int i = 0; i < 2; i++)
            {
                w.WriteStartElement("font", SheetNs); Empty(w, "sz", SheetNs, "val", "11"); Empty(w, "name", SheetNs, "val", "Calibri");
                if (i == 1) { Empty(w, "b", SheetNs); Empty(w, "color", SheetNs, "rgb", "FFFFFFFF"); } w.WriteEndElement();
            }
            w.WriteEndElement();
            w.WriteStartElement("fills", SheetNs); w.WriteAttributeString("count", "3");
            foreach (string pattern in new[] { "none", "gray125", "solid" })
            {
                w.WriteStartElement("fill", SheetNs); w.WriteStartElement("patternFill", SheetNs); w.WriteAttributeString("patternType", pattern);
                if (pattern == "solid") { Empty(w, "fgColor", SheetNs, "rgb", "FF006FCB"); Empty(w, "bgColor", SheetNs, "indexed", "64"); }
                w.WriteEndElement(); w.WriteEndElement();
            }
            w.WriteEndElement();
            w.WriteStartElement("borders", SheetNs); w.WriteAttributeString("count", "1"); Empty(w, "border", SheetNs); w.WriteEndElement();
            w.WriteStartElement("cellStyleXfs", SheetNs); w.WriteAttributeString("count", "1"); Empty(w, "xf", SheetNs, "numFmtId", "0", "fontId", "0", "fillId", "0", "borderId", "0"); w.WriteEndElement();
            w.WriteStartElement("cellXfs", SheetNs); w.WriteAttributeString("count", "5");
            for (int i = 0; i < 5; i++)
                Empty(w, "xf", SheetNs, "numFmtId", i < 2 ? "0" : (162 + i).ToString(CultureInfo.InvariantCulture), "fontId", i == 1 ? "1" : "0", "fillId", i == 1 ? "2" : "0", "borderId", "0", "xfId", "0", "applyNumberFormat", i >= 2 ? "1" : "0");
            w.WriteEndElement();
            w.WriteStartElement("cellStyles", SheetNs); w.WriteAttributeString("count", "1"); Empty(w, "cellStyle", SheetNs, "name", "Normal", "xfId", "0", "builtinId", "0"); w.WriteEndElement();
            w.WriteEndElement();
        }
        private static void Worksheet(XmlWriter w, string spool, int channel, int channels)
        {
            int offset = (channel - 1) * 6, row = 1;
            w.WriteStartElement("worksheet", SheetNs);
            w.WriteStartElement("sheetViews", SheetNs); w.WriteStartElement("sheetView", SheetNs); w.WriteAttributeString("workbookViewId", "0");
            Empty(w, "pane", SheetNs, "ySplit", "1", "topLeftCell", "A2", "activePane", "bottomLeft", "state", "frozen"); w.WriteEndElement(); w.WriteEndElement();
            w.WriteStartElement("cols", SheetNs); Empty(w, "col", SheetNs, "min", "1", "max", "6", "width", "24", "customWidth", "1"); w.WriteEndElement();
            w.WriteStartElement("sheetData", SheetNs);
            using (StreamReader reader = new StreamReader(new FileStream(spool, FileMode.Open, FileAccess.Read, FileShare.ReadWrite), Encoding.UTF8, true))
            {
                string[] headers = reader.ReadLine().Split(';');
                w.WriteStartElement("row", SheetNs); w.WriteAttributeString("r", "1"); w.WriteAttributeString("ht", "24"); w.WriteAttributeString("customHeight", "1");
                for (int col = 0; col < 6; col++)
                {
                    w.WriteStartElement("c", SheetNs); w.WriteAttributeString("r", ((char)('A' + col)) + "1"); w.WriteAttributeString("t", "inlineStr"); w.WriteAttributeString("s", "1");
                    w.WriteStartElement("is", SheetNs); w.WriteElementString("t", SheetNs, headers[offset + col]); w.WriteEndElement(); w.WriteEndElement();
                }
                w.WriteEndElement();
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    string[] fields = line.Split(';');
                    if (fields.Length != channels * 6) throw new InvalidDataException("Kayıt sütunları okunamadı.");
                    if (!fields.Skip(offset).Take(6).Any(f => !String.IsNullOrEmpty(f))) continue;
                    if (++row > 1048576) throw new IOException("Excel sayfasının satır sınırı aşıldı.");
                    w.WriteStartElement("row", SheetNs); w.WriteAttributeString("r", row.ToString(CultureInfo.InvariantCulture));
                    for (int col = 0; col < 6; col++)
                    {
                        string field = fields[offset + col]; if (String.IsNullOrEmpty(field)) continue;
                        double number;
                        if (!Double.TryParse(field, NumberStyles.Float, I18n.CsvCulture, out number) || !MeasurementSample.IsFinite(number)) throw new InvalidDataException("Kayıt değeri okunamadı: " + field);
                        w.WriteStartElement("c", SheetNs); w.WriteAttributeString("r", ((char)('A' + col)) + row.ToString(CultureInfo.InvariantCulture)); w.WriteAttributeString("t", "n");
                        w.WriteAttributeString("s", col == 4 ? "3" : col == 5 ? "4" : "2");
                        w.WriteElementString("v", SheetNs, number.ToString("R", CultureInfo.InvariantCulture)); w.WriteEndElement();
                    }
                    w.WriteEndElement();
                }
            }
            w.WriteEndElement(); Empty(w, "autoFilter", SheetNs, "ref", "A1:F" + row.ToString(CultureInfo.InvariantCulture)); w.WriteEndElement();
        }
    }
}
