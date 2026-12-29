using System;
using System.IO;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PipeLab {
  // Only offline analysis. Values calculated from platen travel are estimates, not verified specimen deflection.
  sealed class R4Input {
    public string Sample="",Batch="",Operator="",TestDate="",TemperatureNote="",StopReason="",Orientation="",CalibrationDoc="",CalibrationDate="",CalibrationExpiry="",CalibrationClass="",EventType="",ProcedureRef="";
    public double DN,Id,OD=Double.NaN,Wall,Length,Temperature=Double.NaN,ConditionHours=Double.NaN,CalMin=Double.NaN,CalMax=Double.NaN,EventMm=Double.NaN;
    public int Samples,LengthMeasures,WallMeasures;
    public bool ApplyZero=true,ManualWindow,GeometryMeasured,ThinWallUp,ODControlled,PositiveCompression,OverrideZeroLimit;
    public double WindowLo=10,WindowHi=40;
    public string ParentId="";
  }
  sealed class R4Point {
    public double Target,Force,PS,SF;
    public bool Has;
  }
  sealed class R4Result {
    public double Origin,Zero,FitR2,FitSlope,FitIntercept,FitMin,FitMax,MaxTravel,Peak;
    public int FitCount,BranchEnd,FitStartIndex=-1,FitEndIndex=-1;
    public double ZeroLimit,InitialForce,ZeroSpread=Double.NaN;
    public string WindowComparison="";
    public bool FitValid,Applied,BranchReversed;
    public R4Point P5=new R4Point(),P10=new R4Point(),Event=new R4Point();
    public readonly List<string> Warnings=new List<string>();
  }
  static class R4Math {
    public const string Edition="ASTM D2412-21";
    public const string Source="Ход плиты, податливость машины не исключена; не подтверждённый фактический прогиб";
    public static double SF(double id,double wall,double ps){Astm.RequirePositive(id,"ID");Astm.RequirePositive(wall,"Стенка");Astm.RequirePositive(ps,"PS");double r=(id+wall)/2.0;return 0.149*r*r*r*ps*1e-6;}
    static bool Finite(double x){return !Double.IsNaN(x)&&!Double.IsInfinity(x);}
    // D2412-21 full text is not available. Preserve original threshold; show alternative
    // historical rounding for review instead of silently changing the adopted requirement.
    static double MinLength(double dn){return dn>1524?0.2*dn:Math.Min(3*dn,300);}
    static double HistoricalRoundedLength(double dn){return Math.Round(0.2*dn/25.4,MidpointRounding.AwayFromZero)*25.4;}
    sealed class Fit { public int Start=-1,End=-1,Count; public double Slope=Double.NaN,Intercept=Double.NaN,R2=Double.NaN,Zero=Double.NaN; public bool Quality; }
    static Fit FitFirstWindow(Series s,double[] x,int end,double low,double high){
      Fit f=new Fit();
      // First uninterrupted run in the stated force interval, not non-adjacent points
      // from separate plateaus/reloads. No automatic search for a prettier R².
      for(int i=0;i<=end;i++){
        if(s.Force[i]>=low&&s.Force[i]<=high){
          if(f.Start<0)f.Start=i;
          f.End=i;
        }else if(f.Start>=0)break;
      }
      if(f.Start<0)return f;
      f.Count=f.End-f.Start+1;
      if(f.Count<20)return f;
      double mx=0,my=0;
      for(int i=f.Start;i<=f.End;i++){mx+=x[i];my+=s.Force[i];}
      mx/=f.Count;my/=f.Count;
      double xx=0,yy=0,xy=0;
      for(int i=f.Start;i<=f.End;i++){double u=x[i]-mx,v=s.Force[i]-my;xx+=u*u;yy+=v*v;xy+=u*v;}
      if(xx<=0||yy<=0)return f;
      f.Slope=xy/xx;f.Intercept=my-f.Slope*mx;f.R2=Math.Min(1,xy*xy/(xx*yy));
      if(f.Slope>0){f.Zero=-f.Intercept/f.Slope;f.Quality=Finite(f.Zero)&&f.R2>=0.995;}
      return f;
    }
    public static string Direction(R4Input a){return a.PositiveCompression?"y=+(Disp-Disp_start), знак + явно выбран оператором":"y=-(Disp-Disp_start), знак − по умолчанию";}
    static void CompareWindows(Series s,double[] x,R4Input a,R4Result r){
      double lo=Double.PositiveInfinity,hi=Double.NegativeInfinity;int usable=0;StringBuilder b=new StringBuilder();
      double[,] w={{10,30},{10,40},{20,40}};
      for(int j=0;j<3;j++){Fit f=FitFirstWindow(s,x,r.BranchEnd,w[j,0]*r.Peak/100,w[j,1]*r.Peak/100);
        if(j>0)b.Append("; ");b.Append(F(w[j,0])+"–"+F(w[j,1])+"%: N="+f.Count+", R²="+F(f.R2)+", y0="+F(f.Zero)+" мм"+(f.Quality?"":" (не прошёл критерии)"));
        if(f.Quality){lo=Math.Min(lo,f.Zero);hi=Math.Max(hi,f.Zero);usable++;}
      }
      r.WindowComparison=b.ToString();
      if(usable>=2){r.ZeroSpread=hi-lo;if(r.ZeroSpread>0.25)r.Warnings.Add("Заметная чувствительность нуля к окну (>0,25 мм, диагностический порог); проверьте график, не выбирайте окно только по R².");}
      else r.Warnings.Add("Не удалось сравнить минимум два качественных окна коррекции; разброс нуля не оценён.");
    }
    public static R4Result Analyze(Series s,R4Input a){
      Astm.RequirePositive(a.DN,"DN");Astm.RequirePositive(a.Wall,"Стенка");if(a.ODControlled){Astm.RequirePositive(a.OD,"OD");a.Id=a.OD-2*a.Wall;}Astm.RequirePositive(a.Id,"ID");Astm.RequirePositive(a.Length,"Длина");
      if(s==null||s.Time==null||s.Force==null||s.Displacement==null||s.Time.Length<2||s.Time.Length!=s.Force.Length||s.Time.Length!=s.Displacement.Length)throw new InvalidDataException("Нет согласованных каналов нагрузки и хода плиты.");
      if(!Finite(a.WindowLo)||!Finite(a.WindowHi)||a.WindowLo<0||a.WindowHi>100||a.WindowLo>=a.WindowHi)throw new ArgumentException("Окно: нижняя и верхняя границы в % пиковой нагрузки, от 0 до 100.");
      R4Result r=new R4Result();r.Origin=s.Displacement[0];double[] x=new double[s.Time.Length];int n=x.Length;double furthest=0;int furthestIndex=0;bool started=false;
      for(int i=0;i<n;i++){
        if(!Finite(s.Time[i])||!Finite(s.Force[i])||!Finite(s.Displacement[i])||(i>0&&s.Time[i]<=s.Time[i-1]))throw new InvalidDataException("Некорректные или повторные метки времени; расчёт остановлен.");
        x[i]=(a.PositiveCompression?1.0:-1.0)*(s.Displacement[i]-r.Origin);
        if(x[i]>furthest){furthest=x[i];furthestIndex=i;if(furthest>0.1)started=true;}
        // Ignore initial positioning; stop at first clear reversal after forward movement. 0.1 mm is a provisional software noise tolerance, not a standard requirement.
        if(started&&furthest-x[i]>0.1&&!r.BranchReversed){r.BranchReversed=true;r.BranchEnd=furthestIndex;}
      }
      if(!r.BranchReversed)r.BranchEnd=n-1;else r.Warnings.Add("Обнаружен обратный ход >0,1 мм: анализ только первой ветви до разворота; проверьте график.");
      if(!started||r.BranchEnd<1)throw new InvalidDataException("Нет однозначной положительной ветви сжатия при выбранном знаке. Проверьте график; меняйте знак только при подтверждённой ориентации оси. Нулевой ход не исправляется сменой знака.");
      if(a.PositiveCompression)r.Warnings.Add("Положительный знак Disp выбран явно оператором; проверьте ориентацию и физический смысл оси по исходному графику.");
      double peak=0;for(int i=0;i<=r.BranchEnd;i++)peak=Math.Max(peak,s.Force[i]);r.Peak=peak;if(peak<=0)throw new InvalidDataException("Нет положительной нагрузки.");
      r.InitialForce=s.Force[0];
      if(Math.Abs(r.InitialForce)>0.005*peak)r.Warnings.Add("Начальная нагрузка превышает 0,5% пика по модулю (диагностический порог): возможна преднагрузка или сдвиг нуля силы; проверьте исходную кривую.");
      r.FitMin=a.WindowLo*peak/100;r.FitMax=a.WindowHi*peak/100;
      Fit fit=FitFirstWindow(s,x,r.BranchEnd,r.FitMin,r.FitMax);
      r.FitCount=fit.Count;r.FitStartIndex=fit.Start;r.FitEndIndex=fit.End;r.FitSlope=fit.Slope;r.FitIntercept=fit.Intercept;r.FitR2=fit.R2;r.Zero=fit.Zero;
      r.ZeroLimit=Math.Min(2.0,0.01*a.Id);
      // A manual override is separate and explicitly recorded; keep the old 5% cap as an absolute guard.
      bool overrideAllowed=a.OverrideZeroLimit&&a.ManualWindow;
      if(a.OverrideZeroLimit&&!a.ManualWindow)r.Warnings.Add("Расширенный предел не применён: требуется явно выбранное ручное окно.");
      if(overrideAllowed){r.ZeroLimit=0.05*a.Id;r.Warnings.Add("Вручную разрешён расширенный предел сдвига до 5% ID; предварительный расчёт, не нормативный допуск.");}
      r.FitValid=fit.Quality&&Math.Abs(r.Zero)<=r.ZeroLimit;
      r.Applied=a.ApplyZero&&r.FitValid;
      if(!r.FitValid)r.Warnings.Add("Коррекция нуля не прошла предварительные эвристические критерии (первый непрерывный участок, ≥20 точек, R²≥0,995, предел "+F(r.ZeroLimit)+" мм); не применена, требуется ручной разбор.");
      else if(!a.ApplyZero)r.Warnings.Add("Предложенная коррекция нуля не применена оператором.");
      if(r.Applied)r.Warnings.Add("Коррекция нуля предварительная: выбранное окно и метод должны быть подтверждены ответственным специалистом по полной редакции стандарта.");
      CompareWindows(s,x,a,r);
      double shift=r.Applied?r.Zero:0;r.MaxTravel=0;for(int i=0;i<=r.BranchEnd;i++)r.MaxTravel=Math.Max(r.MaxTravel,x[i]-shift);
      r.P5=At(s,x,r.BranchEnd,shift,a.Id*0.05,a);r.P10=At(s,x,r.BranchEnd,shift,a.Id*0.10,a);
      if(!r.P5.Has)r.Warnings.Add("PS5 не рассчитано: первая ветвь не покрывает целевой прогиб.");
      if(!r.P10.Has)r.Warnings.Add("PS10 не рассчитано: первая ветвь не покрывает целевой прогиб.");
      if(!String.IsNullOrEmpty(a.EventType)){
        if(!Finite(a.EventMm)||a.EventMm<=0)r.Warnings.Add("Укажите положительный прогиб события на рабочей оси.");
        else {r.Event=At(s,x,r.BranchEnd,shift,a.EventMm,a);if(!r.Event.Has)r.Warnings.Add("Событие вне доступной ветви, расчёт невозможен.");}
      }
      if(!Finite(a.Temperature)||a.Temperature<21||a.Temperature>25)r.Warnings.Add("Температура отсутствует либо вне предварительного критерия 23±2 °C. Сверить с применимой методикой.");
      if(!Finite(a.ConditionHours)||a.ConditionHours<4)r.Warnings.Add("Не подтверждено кондиционирование ≥4 ч (предварительный ориентир).");
      if(a.Length<MinLength(a.DN))r.Warnings.Add("Длина ниже предварительного ориентира для RTRP; сверить с полной редакцией -21.");
      if(a.DN>1524)r.Warnings.Add("Для DN>1524: предварительно 20% DN = "+F(MinLength(a.DN))+" мм; альтернативное округление до ближайшего 25,4 мм = "+F(HistoricalRoundedLength(a.DN))+" мм (историческая редакция). Правило округления D2412-21 не подтверждено; не использовать для вердикта.");
      if(a.Samples<3){if(a.Samples==1&&a.ThinWallUp)r.Warnings.Add("Один образец в режиме ОТК; допустимость и ориентацию подтвердить документом.");else r.Warnings.Add("Число образцов меньше трёх или неизвестно; сверить методику.");}
      if(String.IsNullOrEmpty(a.Orientation))r.Warnings.Add("Не указана ориентация образца; сверить методику.");
      if(String.IsNullOrEmpty(a.StopReason))r.Warnings.Add("Не указана причина завершения.");
      if(!a.GeometryMeasured||a.LengthMeasures<4||a.WallMeasures<8)r.Warnings.Add("Средние размеры/количество замеров не подтверждены; ориентиры 4 и 8 требуют сверки.");
      DateTime issued,expires;
      if(String.IsNullOrEmpty(a.CalibrationDoc)||String.IsNullOrEmpty(a.CalibrationClass)||!DateTime.TryParseExact(a.CalibrationDate,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out issued)||!DateTime.TryParseExact(a.CalibrationExpiry,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out expires)||expires<issued||!Finite(a.CalMin)||!Finite(a.CalMax)||a.CalMin<0||a.CalMax<=a.CalMin)r.Warnings.Add("Нет полного документа поверки силы, срока, класса или диапазона.");
      else {DateTime testDate;if(DateTime.TryParseExact(a.TestDate,new string[]{"MM/dd/yyyy","M/d/yyyy","dd.MM.yyyy","yyyy-MM-dd"},CultureInfo.InvariantCulture,DateTimeStyles.None,out testDate)){if(testDate<issued||testDate>expires)r.Warnings.Add("Дата испытания вне указанного срока поверки.");}else r.Warnings.Add("Дата испытания не распознана: срок поверки к испытанию не сопоставлен.");if(r.Peak>a.CalMax||(r.P5.Has&&(r.P5.Force<a.CalMin||r.P5.Force>a.CalMax))||(r.P10.Has&&(r.P10.Force<a.CalMin||r.P10.Force>a.CalMax))||(r.Event.Has&&(r.Event.Force<a.CalMin||r.Event.Force>a.CalMax)))r.Warnings.Add("Расчётная рабочая точка либо пик вне указанного поверенного диапазона силы.");}
      r.Warnings.Add("Полный текст D2412-21 и фактический прогиб не верифицированы; все результаты справочные. Не выдаёт соответствие.");
      return r;
    }
    static R4Point At(Series s,double[] x,int end,double shift,double target,R4Input a){
      R4Point p=new R4Point();p.Target=target;if(target<=0)return p;
      for(int i=1;i<=end;i++){
        double left=x[i-1]-shift,right=x[i]-shift;
        if(left<=target&&right>=target&&right>left){
          p.Force=s.Force[i-1]+(s.Force[i]-s.Force[i-1])*(target-left)/(right-left);
          if(p.Force<=0||!Finite(p.Force))return p;
          p.PS=Astm.PipeStiffness(p.Force,a.Length,target);p.SF=SF(a.Id,a.Wall,p.PS);p.Has=true;return p;
        }
      }return p;
    }
    public static string F(double v){return Finite(v)?v.ToString("0.######",CultureInfo.InvariantCulture):"не указано";}
    public static string Point(R4Point p){return F(p.Target)+" мм; "+(p.Has?F(p.Force)+" кН; PS "+F(p.PS)+" кПа; SF "+F(p.SF)+" Па·м³":"не рассчитано");}
  }
}
