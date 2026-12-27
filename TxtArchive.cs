using System;
using System.IO;
using System.Text;
using System.Globalization;
using System.Collections.Generic;
namespace PipeLab {
  // Reads completed MaxTest text exports only; never communicates with the press.
  sealed class TxtArchive {
    public readonly Dictionary<string,string> Header=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    public Series Curve;
    public string Get(string name){string value;return Header.TryGetValue(name,out value)?value:"";}
    static double Num(string s,int row) {
      double d;if(!double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out d)||double.IsNaN(d)||double.IsInfinity(d))throw new InvalidDataException("Некорректное число в TXT, строка "+row+".");return d;
    }
    static string Decode(byte[] bytes){
      try{return new UTF8Encoding(false,true).GetString(bytes).TrimStart('\uFEFF');}
      catch(DecoderFallbackException){return Encoding.GetEncoding(936,EncoderFallback.ExceptionFallback,DecoderFallback.ExceptionFallback).GetString(bytes);}
    }
    public static TxtArchive Read(string path){
      if(!Path.GetExtension(path).Equals(".txt",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Выберите экспорт MaxTest TXT.");
      FileInfo fi=new FileInfo(path);if(!fi.Exists||fi.Length<=0||fi.Length>8L*1024*1024)throw new InvalidDataException("TXT отсутствует, пуст или больше 8 МБ.");
      byte[] bytes=File.ReadAllBytes(path);if(bytes.Length>8*1024*1024||bytes.Length!=fi.Length)throw new InvalidDataException("Размер TXT изменился при чтении.");
      TxtArchive t=new TxtArchive();Series s=new Series();s.Id=Path.GetFileNameWithoutExtension(path);
      List<double>[] cols=new List<double>[6];for(int i=0;i<6;i++)cols[i]=new List<double>();
      bool separator=false,heading=false;int row=0;
      using(StringReader r=new StringReader(Decode(bytes))){string line;while((line=r.ReadLine())!=null){row++;if(line.Trim().Length==0)continue;
        if(!separator){if(line.Trim()=="-----------Curve----------"){separator=true;continue;}
          int at=line.IndexOf('\t');if(at<=0||at>128||line.Length>1024||t.Header.Count>=100)throw new InvalidDataException("Некорректный заголовок TXT, строка "+row+".");
          string key=line.Substring(0,at).Trim();if(t.Header.ContainsKey(key))throw new InvalidDataException("Повтор поля: "+key);t.Header.Add(key,line.Substring(at+1).Trim());continue;}
        if(!heading){if(line.Trim()!="Time\tLoad\tElong\tDisp\tStress\tStrain")throw new InvalidDataException("Неизвестный заголовок кривой MaxTest.");heading=true;continue;}
        string[] cells=line.Split('\t');if(cells.Length!=6||cols[0].Count>=200000)throw new InvalidDataException("Ожидаются шесть колонок TXT; строка "+row+".");
        for(int i=0;i<6;i++)cols[i].Add(Num(cells[i],row));int n=cols[0].Count;if(cols[0][n-1]<0||n>1&&cols[0][n-1]<=cols[0][n-2])throw new InvalidDataException("Время кривой не возрастает; строка "+row+".");
      }}
      if(!heading||cols[0].Count<2||!t.Header.ContainsKey("SampleID")||!t.Header.ContainsKey("TestDate"))throw new InvalidDataException("Неполный экспорт MaxTest TXT.");
      s.Time=cols[0].ToArray();s.Force=cols[1].ToArray();s.Extension=cols[2].ToArray();s.Displacement=cols[3].ToArray();s.Stress=cols[4].ToArray();s.Strain=cols[5].ToArray();t.Curve=s;return t;
    }
    public string Label(){return "TXT MaxTest · "+Get("SampleID")+" · "+Get("TestDate")+" · исходные каналы";}
  }
}
