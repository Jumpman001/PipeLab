using System;
using System.IO;
using System.Collections.Generic;
using System.Data;
using System.Data.OleDb;
using System.Globalization;
using System.Text.RegularExpressions;

namespace PipeLab {
  static class ArchivePath {
    public static string RelativeCurve(string id) {
      if(id==null||!Regex.IsMatch(id,@"\A[0-9]{14}\z")) throw new InvalidDataException("Неподтверждённый формат CurveID. Автопоиск отключён.");
      return Path.Combine(id.Substring(0,4),id.Substring(4)+".LT");
    }
    public static bool RelevantTable(string n) {
      if(n==null||!Regex.IsMatch(n,@"\A[A-Za-z0-9_]{1,64}\z"))return false;
      return n.Equals("ISO106392004Ringstiffness",StringComparison.OrdinalIgnoreCase)
        || n.Equals("ASTM2412",StringComparison.OrdinalIgnoreCase)
        || n.Equals("ASTMD2412",StringComparison.OrdinalIgnoreCase)
        || n.Equals("ASTMD241221",StringComparison.OrdinalIgnoreCase);
    }
  }
  sealed class ArchivedTest {
    public string Table;
    public readonly Dictionary<string,string> Fields=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    public string Get(string name) {string s;return Fields.TryGetValue(name,out s)?s:"";}
    public string CurveId {get{return Get("CurveID");}}
    public bool IsIso {get{return Table!=null&&Table.Equals("ISO106392004Ringstiffness",StringComparison.OrdinalIgnoreCase);}}
    public string CurveFile(string root){return Path.Combine(root,ArchivePath.RelativeCurve(CurveId));}
  }
  static class ArchiveDraft {
    static string Positive(string value) {
      double v;if(!double.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out v)||double.IsNaN(v)||double.IsInfinity(v)||v<=0||v>1000000)return "";
      return v.ToString("0.########",CultureInfo.GetCultureInfo("ru-RU"));
    }
    public static Dictionary<string,string> From(ArchivedTest row) {
      if(row==null||!ArchivePath.RelevantTable(row.Table))throw new InvalidDataException("Неподтверждённая таблица архива.");
      Dictionary<string,string> f=new Dictionary<string,string>();
      f["sample"]=row.Get("SampleID");f["operator"]=row.Get("Operator");f["date"]=row.Get("TestDate");
      f["dn"]=Positive(row.Get(row.IsIso?"DN":"Nominal diameter"));f["length"]=Positive(row.Get(row.IsIso?"length":"L"));
      if(!row.IsIso){f["inner"]=Positive(row.Get("internal diameter"));f["wall"]=Positive(row.Get("H"));string temp=row.Get("thetesttemperature");double tv;if(double.TryParse(temp,NumberStyles.Float,CultureInfo.InvariantCulture,out tv)&&!double.IsNaN(tv)&&!double.IsInfinity(tv))f["temperature"]=tv.ToString("0.########",CultureInfo.GetCultureInfo("ru-RU"));}
      f["method"]=row.Table.Equals("ISO106392004Ringstiffness",StringComparison.OrdinalIgnoreCase)?"ISO 10639:2004 (архив)":"ASTM D2412 (архив; редакцию сверить)";
      f["pipe"]="Стеклопластик (архив; сверить)";f["requirement"]="Черновик из архива. Требуется сверка источника.";
      f["notes"]="CurveID="+row.CurveId+"; "+row.Table+"; TestFlag="+row.Get("TestFlag")+(!row.IsIso?"; dimensions (исх.)="+row.Get("dimensions"):"");
      // Never infer actual ID from nominal DN, SN from historical So, or measured wall thickness.
      return f;
    }
    public static string Review(ArchivedTest row,Series series) {
      if(series==null)return "Файл LT отсутствует; расчёт по кривой невозможен.";
      string text="LT: "+series.Time.Length+" точек; максимум "+series.Peak.ToString("0.###",CultureInfo.InvariantCulture)+" кН.";
      text+=" LD: "+(series.Displacement!=null?"есть":"нет")+", LE/ET: "+(series.Extension!=null?"есть":"нет")+".";
      if(row.Table.Equals("ISO106392004Ringstiffness",StringComparison.OrdinalIgnoreCase)) {
        double force;
        if(double.TryParse(row.Get("Force"),NumberStyles.Float,CultureInfo.InvariantCulture,out force)&&!double.IsNaN(force)&&!double.IsInfinity(force)&&force>0){
          bool equal=Math.Abs(series.Peak*1000-force)<=Math.Max(0.01,Math.Abs(force)*1e-5);
          text+=" Старое поле Force(N): "+(equal?"совпадает с пиком":"НЕ совпадает с пиком")+".";
        }else text+=" В архиве нет подтверждённого поля Force.";
      }
      if(Math.Abs(series.Force[0])>0.05)text+=" Начальное усилие ненулевое; возможен неполный сегмент.";
      return text+" Не заключение о соответствии, каналы требуют сверки.";
    }
  }
  sealed class ArchiveReadResult {
    public readonly List<ArchivedTest> Rows=new List<ArchivedTest>();
    public readonly List<string> MethodNames=new List<string>();
    public int TableCount;
    public bool Truncated;
  }
  static class MdbArchive {
    // NEVER open live MaxTest database, call MaxTest/driver DLLs or write source.
    // Use user-selected offline copy; create another temporary copy before Jet opens.
    public static ArchiveReadResult ReadCopy(string source) {
      if(!Path.GetExtension(source).Equals(".mdb",StringComparison.OrdinalIgnoreCase))
        throw new InvalidDataException("Выберите копию файла MDB.");
      FileInfo info=new FileInfo(source);
      if(!info.Exists||info.Length<4096||info.Length>256L*1024*1024)
        throw new InvalidDataException("Файл MDB отсутствует, пуст или превышает 256 МБ.");
      string temp=Path.Combine(Path.GetTempPath(),"PipeLabArchive-"+Guid.NewGuid().ToString("N"));
      Directory.CreateDirectory(temp);
      try {
        string copy=Path.Combine(temp,"MaxTest-copy.mdb");
        using(FileStream input=new FileStream(source,FileMode.Open,FileAccess.Read,FileShare.Read))
        using(FileStream output=new FileStream(copy,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
          byte[] buffer=new byte[65536];int read;long total=0;
          while((read=input.Read(buffer,0,buffer.Length))>0){
            total+=read;if(total>256L*1024*1024)throw new InvalidDataException("Размер базы вырос при копировании.");
            output.Write(buffer,0,read);
          }
          if(total!=info.Length)throw new InvalidDataException("Размер базы изменился при копировании.");
        }
        OleDbConnectionStringBuilder b=new OleDbConnectionStringBuilder();
        b.Provider="Microsoft.Jet.OLEDB.4.0";b.DataSource=copy;b["Mode"]="Read";b["Persist Security Info"]=false;b.OleDbServices=0;
        ArchiveReadResult result=new ArchiveReadResult();
        using(OleDbConnection conn=new OleDbConnection(b.ConnectionString)){
          conn.Open();
          using(DataTable schema=conn.GetOleDbSchemaTable(OleDbSchemaGuid.Tables,new object[]{null,null,null,"TABLE"})){
            foreach(DataRow row in schema.Rows){
              string name=Convert.ToString(row["TABLE_NAME"],CultureInfo.InvariantCulture);
              result.TableCount++;
              if(ArchivePath.RelevantTable(name))result.MethodNames.Add(name);
            }
          }
          foreach(string table in result.MethodNames){
            // Identifiers are trusted only after exact whitelist above. Only SELECT.
            using(OleDbCommand command=new OleDbCommand("SELECT TOP 2001 * FROM ["+table+"]",conn)){
              command.CommandTimeout=15;
              using(OleDbDataReader reader=command.ExecuteReader()){
                int rowCount=0;
                while(reader.Read()){
                  if(++rowCount>2000){result.Truncated=true;break;}
                  ArchivedTest row=new ArchivedTest();row.Table=table;
                  for(int i=0;i<reader.FieldCount;i++){
                    if(reader.IsDBNull(i))continue;
                    object value=reader.GetValue(i);
                    if(value is byte[])continue;
                    string s=Convert.ToString(value,CultureInfo.InvariantCulture);
                    if(s!=null&&s.Length<=512)row.Fields[reader.GetName(i)]=s;
                  }
                  result.Rows.Add(row);
                }
              }
            }
          }
        }
        return result;
      } finally {
        // Only private, freshly created temporary directory.
        try{OleDbConnection.ReleaseObjectPool();Directory.Delete(temp,true);}catch(IOException){}catch(UnauthorizedAccessException){}
      }
    }
  }
}
