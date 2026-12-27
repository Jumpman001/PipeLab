using System;
using System.IO;
using System.Text;
using System.Globalization;

namespace PipeLab {
  // A read-only replay adapter. It receives historical samples only, not hardware.
  // No driver, controller, calibration, protection configuration, commands or live device API.
  sealed class ReplaySession {
    private readonly Series source;
    private int count;
    private double previousElapsed;
    public ReplaySession(Series data) {
      if(data==null||data.Time==null||data.Force==null||data.Time.Length==0||data.Time.Length!=data.Force.Length)
        throw new ArgumentException("Нет архивных отсчётов.");
      if(data.Time.Length>5000)throw new ArgumentException("Демонстрационный режим ограничен 5000 точками.");
      int n=data.Time.Length;
      if((data.Extension!=null&&data.Extension.Length!=n)||(data.Displacement!=null&&data.Displacement.Length!=n))
        throw new ArgumentException("Каналы не совпадают.");
      for(int i=0;i<n;i++){
        if(Double.IsNaN(data.Time[i])||Double.IsInfinity(data.Time[i])||Double.IsNaN(data.Force[i])||Double.IsInfinity(data.Force[i])||(i>0&&data.Time[i]<data.Time[i-1]))
          throw new ArgumentException("Недействительная временная последовательность.");
      }
      // Make an independent immutable-in-session copy.
      source=new Series();source.Id=data.Id;source.Time=(double[])data.Time.Clone();source.Force=(double[])data.Force.Clone();
      source.Extension=data.Extension==null?null:(double[])data.Extension.Clone();
      source.Displacement=data.Displacement==null?null:(double[])data.Displacement.Clone();
    }
    public string SourceId { get {return source.Id;} }
    public int Count { get {return count;} }
    public int Total { get {return source.Time.Length;} }
    public double Duration {get{return source.Duration;} }
    public bool Complete {get{return count==Total;} }
    public void Reset(){count=0;previousElapsed=0;}
    public void Advance(double elapsedSec){
      if(Double.IsNaN(elapsedSec)||Double.IsInfinity(elapsedSec)||elapsedSec<previousElapsed||elapsedSec<0)
        throw new ArgumentException("Время воспроизведения должно возрастать.");
      previousElapsed=elapsedSec;
      while(count<Total&&source.Time[count]-source.Time[0]<=elapsedSec+1e-9)count++;
    }
    static double[] Prefix(double[] a,int size){
      if(a==null)return null;
      double[] b=new double[size];Array.Copy(a,b,size);return b;
    }
    public Series Visible(){
      if(count==0)return null;
      Series b=new Series();b.Id=source.Id;b.Time=Prefix(source.Time,count);b.Force=Prefix(source.Force,count);
      b.Extension=Prefix(source.Extension,count);b.Displacement=Prefix(source.Displacement,count);return b;
    }
    static string F(double d){return d.ToString("0.########",CultureInfo.InvariantCulture);}
    public void ExportSimulation(string filename){
      if(!Complete)throw new InvalidOperationException("Дождитесь завершения архивного воспроизведения.");
      if(!Path.GetFileName(filename).StartsWith("SIMULATION-",StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("Выходной файл должен начинаться с SIMULATION-.");
      using(StreamWriter w=new StreamWriter(filename,false,new UTF8Encoding(true))){
        w.WriteLine("SIMULATION / АРХИВНЫЙ РЕПЛЕЙ / НЕ ИСПЫТАНИЕ ПРЕССА");
        w.WriteLine("SourceID;"+source.Id);
        w.WriteLine("time_s;load_kN;extension_mm;displacement_mm");
        for(int i=0;i<Total;i++)w.WriteLine(F(source.Time[i])+";"+F(source.Force[i])+";"+(source.Extension==null?"":F(source.Extension[i]))+";"+(source.Displacement==null?"":F(source.Displacement[i])));
      }
    }
  }
}
