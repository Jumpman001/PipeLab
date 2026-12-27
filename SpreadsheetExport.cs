using System;
using System.Xml;
using System.Text;
using System.Globalization;
namespace PipeLab {
  static class SpreadsheetExport {
    const string NS="urn:schemas-microsoft-com:office:spreadsheet";
    static void Cell(XmlWriter w,string type,string value){w.WriteStartElement("Cell",NS);w.WriteStartElement("Data",NS);w.WriteAttributeString("ss","Type",NS,type);w.WriteString(value);w.WriteEndElement();w.WriteEndElement();}
    static void Num(XmlWriter w,double d){Cell(w,"Number",d.ToString("R",CultureInfo.InvariantCulture));}
    static void Optional(XmlWriter w,double[] arr,int i){if(arr==null)Cell(w,"String","");else Num(w,arr[i]);}
    public static void Write(string path,Series s,string source){
      if(s==null||s.Time.Length>65532)throw new ArgumentException("Excel 2003 XML: не более 65532 точек. Используйте CSV для больших записей.");
      XmlWriterSettings set=new XmlWriterSettings();set.Encoding=new UTF8Encoding(false);set.Indent=false;
      using(XmlWriter w=XmlWriter.Create(path,set)){
        w.WriteStartDocument();w.WriteProcessingInstruction("mso-application","progid=\"Excel.Sheet\"");w.WriteStartElement("Workbook",NS);w.WriteAttributeString("xmlns","ss",null,NS);w.WriteStartElement("Worksheet",NS);w.WriteAttributeString("ss","Name",NS,"Raw data");w.WriteStartElement("Table",NS);
        w.WriteStartElement("Row",NS);Cell(w,"String","RAW DATA / NOT A CERTIFIED RESULT");w.WriteEndElement();w.WriteStartElement("Row",NS);Cell(w,"String",source);Cell(w,"String",s.Id);w.WriteEndElement();
        bool all=s.Stress!=null&&s.Strain!=null;w.WriteStartElement("Row",NS);foreach(string x in new string[]{"time_s","load_kN","extension_mm","displacement_mm"})Cell(w,"String",x);if(all){Cell(w,"String","stress_source");Cell(w,"String","strain_source");}w.WriteEndElement();
        for(int i=0;i<s.Time.Length;i++){w.WriteStartElement("Row",NS);Num(w,s.Time[i]);Num(w,s.Force[i]);Optional(w,s.Extension,i);Optional(w,s.Displacement,i);if(all){Num(w,s.Stress[i]);Num(w,s.Strain[i]);}w.WriteEndElement();}w.WriteEndElement();w.WriteEndElement();w.WriteEndElement();w.WriteEndDocument();
      }
    }
  }
}
