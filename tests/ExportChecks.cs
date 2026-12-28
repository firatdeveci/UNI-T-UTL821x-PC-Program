using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml;
using UniLoad;

internal static class ExportChecks
{
    private static int checks;
    private const string Ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; }
    private static XmlDocument Read(ZipArchive zip, string name)
    {
        XmlDocument doc = new XmlDocument(); using (Stream stream = zip.GetEntry(name).Open()) doc.Load(stream); return doc;
    }
    private static XmlNodeList Nodes(XmlDocument doc, string query)
    { XmlNamespaceManager ns = new XmlNamespaceManager(doc.NameTable); ns.AddNamespace("s", Ns); return doc.SelectNodes(query, ns); }
    private static string Value(XmlDocument doc, string cell)
    { XmlNodeList nodes = Nodes(doc, "//s:c[@r='" + cell + "']/s:v"); return nodes.Count == 0 ? "" : nodes[0].InnerText; }
    public static string Cell(string path, int channel, string address)
    { using(FileStream file=File.OpenRead(path)) using(ZipArchive zip=new ZipArchive(file,ZipArchiveMode.Read)) return Value(Read(zip,"xl/worksheets/sheet"+channel+".xml"),address); }
    public static int RowCount(string path, int channel)
    { using(FileStream file=File.OpenRead(path)) using(ZipArchive zip=new ZipArchive(file,ZipArchiveMode.Read)) return Nodes(Read(zip,"xl/worksheets/sheet"+channel+".xml"),"//s:row").Count; }
    public static string[] Headers(string path, int channel)
    { using(FileStream file=File.OpenRead(path)) using(ZipArchive zip=new ZipArchive(file,ZipArchiveMode.Read)) return Nodes(Read(zip,"xl/worksheets/sheet"+channel+".xml"),"//s:row[@r='1']/s:c/s:is/s:t").Cast<XmlNode>().Select(n=>n.InnerText).ToArray(); }
    public static int Run(string folder)
    {
        string path = Path.Combine(folder, "dual-channel-measurements.xlsx");
        using (MeasurementRecording data = new MeasurementRecording())
        {
            data.Reset(2);
            data.Append(1,new MeasurementSample {Voltage=12.345,Current=0.123,Power=1.517,Resistance=100.366},0.000123,1.2);
            data.Append(2,new MeasurementSample {Voltage=24.345,Current=0.456,Power=11.111,Resistance=53.38},0.000456,0.1);
            data.Append(1,new MeasurementSample {Voltage=12.34,Current=0.234,Power=2.888,Resistance=52.735},0.000234,1.3);
            data.SaveTo(path);
            bool csvRejected=false; try { data.SaveTo(Path.Combine(folder,"not-a-mixed-csv.csv")); } catch(NotSupportedException) { csvRejected=true; }
            Check(csvRejected,"Dual-channel export cannot silently fall back to the mixed CSV format");
            using (FileStream file = File.OpenRead(path))
            using (ZipArchive zip = new ZipArchive(file, ZipArchiveMode.Read))
            {
                Check(zip.GetEntry("[Content_Types].xml")!=null && zip.GetEntry("_rels/.rels")!=null && zip.GetEntry("xl/_rels/workbook.xml.rels")!=null,"XLSX has the required package relationships and content types");
                XmlDocument book=Read(zip,"xl/workbook.xml"), first=Read(zip,"xl/worksheets/sheet1.xml"), second=Read(zip,"xl/worksheets/sheet2.xml"), styles=Read(zip,"xl/styles.xml");
                Check(Nodes(book,"//s:sheet").Cast<XmlNode>().Select(n=>n.Attributes["name"].Value).SequenceEqual(new[] {"CH1","CH2"}),"Excel sheet order is CH1 then CH2");
                Check(Nodes(first,"//s:row").Count==3 && Nodes(second,"//s:row").Count==2,"Interleaved channel data becomes separate compact sheets without empty rows for the other channel");
                Check(Value(first,"A2")=="12.345" && Value(first,"A3")=="12.34" && Value(second,"A2")=="24.345","Each channel keeps its own measurements in original order");
                Check(Value(first,"C2")=="1.517" && Value(second,"C2")=="11.111","Workbook power comes from raw device values, not voltage times current");
                Check(Value(first,"E2")=="0.000123" && Value(second,"E2")=="0.000456" && Value(first,"F2")=="1.2" && Value(second,"F2")=="0.1","Capacity and independent channel elapsed times remain numeric");
                Check(Nodes(first,"//s:row[@r='1']/s:c").Count==6 && Nodes(second,"//s:row[@r='1']/s:c").Count==6 && first.InnerText.Contains("CH1") && second.InnerText.Contains("CH2"),"Each sheet contains only six labeled measurement columns");
                Check(Nodes(first,"//s:c[@r='F2' and @t='n' and @s='4']").Count==1 && Nodes(styles,"//s:numFmt[@numFmtId='166' and @formatCode='0.0']").Count==1,"Elapsed time uses a number format and cannot become an Excel date");
                Check(Nodes(styles,"//s:numFmt[@numFmtId='164' and @formatCode='0.000']").Count==1 && Nodes(styles,"//s:numFmt[@numFmtId='165' and @formatCode='0.000000']").Count==1,"Measurement and capacity display precision is preserved");
                Check(Nodes(first,"//s:pane[@state='frozen' and @topLeftCell='A2']").Count==1 && Nodes(first,"//s:autoFilter[@ref='A1:F3']").Count==1,"Workbook has frozen headers and a data filter");
            }
            data.Append(2,new MeasurementSample {Voltage=25,Current=1,Power=24.9,Resistance=25},0.1,2.3); data.SaveTo(path);
            using(FileStream file=File.OpenRead(path)) using(ZipArchive zip=new ZipArchive(file,ZipArchiveMode.Read))
                Check(Nodes(Read(zip,"xl/worksheets/sheet1.xml"),"//s:row").Count==3 && Value(Read(zip,"xl/worksheets/sheet2.xml"),"F3")=="2.3" && data.Count==4,"Saving is a snapshot; continued recording appends without resetting either channel");
            data.Reset(2); data.Append(2,new MeasurementSample {Voltage=24,Current=1,Power=24,Resistance=24},0,0.1);
            string emptyFirst=Path.Combine(folder,"dual-only-ch2.xlsx"); data.SaveTo(emptyFirst);
            using(FileStream file=File.OpenRead(emptyFirst)) using(ZipArchive zip=new ZipArchive(file,ZipArchiveMode.Read))
                Check(Nodes(Read(zip,"xl/worksheets/sheet1.xml"),"//s:row").Count==1 && Nodes(Read(zip,"xl/worksheets/sheet2.xml"),"//s:row").Count==2,"Unused CH1 is an empty sheet rather than copied CH2 data");
            data.Reset(); data.Append(1,new MeasurementSample {Voltage=Double.NaN,Current=0.5,Power=6,Resistance=24},Double.NaN,0.3);
            string single=Path.Combine(folder,"single-channel-measurements.xlsx"); data.SaveTo(single);
            bool singleCsvRejected=false; try { data.SaveTo(Path.Combine(folder,"not-a-single-csv.csv")); } catch(NotSupportedException) { singleCsvRejected=true; }
            Check(singleCsvRejected,"Single-channel data is XLSX-only too");
            using(FileStream file=File.OpenRead(single)) using(ZipArchive zip=new ZipArchive(file,ZipArchiveMode.Read))
            {
                XmlDocument sheet=Read(zip,"xl/worksheets/sheet1.xml");
                Check(Nodes(Read(zip,"xl/workbook.xml"),"//s:sheet").Count==1 && zip.GetEntry("xl/worksheets/sheet2.xml")==null,"Single-channel XLSX contains only CH1");
                Check(Value(sheet,"A2")=="" && Value(sheet,"E2")=="" && Value(sheet,"B2")=="0.5" && Value(sheet,"F2")=="0.3","Unavailable values stay empty rather than becoming fabricated zero readings");
            }
            data.Reset(2);
            for(int i=0;i<5000;i++) for(int ch=1;ch<=2;ch++) data.Append(ch,new MeasurementSample {Voltage=12*ch,Current=i*0.001,Power=i*0.012*ch,Resistance=24},i*0.000001,i*0.1);
            string longRun=Path.Combine(folder,"dual-long-recording.xlsx"); data.SaveTo(longRun);
            using(FileStream file=File.OpenRead(longRun)) using(ZipArchive zip=new ZipArchive(file,ZipArchiveMode.Read))
                Check(Nodes(Read(zip,"xl/worksheets/sheet1.xml"),"//s:row").Count==5001 && Nodes(Read(zip,"xl/worksheets/sheet2.xml"),"//s:row").Count==5001 && data.Count==10000,"Long export retains all samples beyond the graph history limit in both sheets");
        }
        return checks;
    }
}
