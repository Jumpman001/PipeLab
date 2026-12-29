using System;
using System.IO;
namespace PipeLab {
  // All examples are artificial. No industrial archive data, controller, or native IO.
  static class OfflineR4Tests {
    static void Require(bool b,string reason){if(!b)throw new InvalidDataException("Offline R4: "+reason);}
    static Series Synthetic(double max,double slope,double shift){
      int n=(int)Math.Round(max*10)+1,extra=shift==0?0:1;
      Series s=new Series();s.Time=new double[n+extra];s.Force=new double[n+extra];s.Displacement=new double[n+extra];
      for(int i=0;i<n;i++){double y=i/10.0;int j=i+extra;s.Time[j]=j*.1;s.Force[j]=slope*y;s.Displacement[j]=-(y+shift+(extra==0?0:.35*Math.Exp(-y/1.2)));}
      return s;
    }
    static R4Input Input(){R4Input a=new R4Input();a.DN=800;a.Id=800;a.Wall=10;a.Length=320;a.Temperature=23;a.ConditionHours=4;return a;}
    public static void Run(){
      R4Input a=Input();R4Result r=R4Math.Analyze(Synthetic(90,.08,0),a);
      Require(r.P5.Has&&r.P10.Has&&Math.Abs(r.P5.PS-250)<.0001&&Math.Abs(r.P10.PS-250)<.0001,"two target points");
      Require(Math.Abs(R4Math.SF(800,10,250)-2474.52215625)<.00001,"stiffness factor");
      Series x=Synthetic(60,.16,1.5);r=R4Math.Analyze(x,a);Require(r.Applied&&Math.Abs(r.Zero-1.5)<.01&&Math.Abs(r.P5.PS-500)<.15,"zero correction");a.ApplyZero=false;r=R4Math.Analyze(x,a);Require(!r.Applied&&Math.Abs(r.P5.PS-481.25)<.15,"zero correction disabled");
      a=Input();r=R4Math.Analyze(Synthetic(64,.08,0),a);Require(r.P5.Has&&!r.P10.Has,"no extrapolation");
      x=Synthetic(90,.08,0);for(int i=501;i<x.Displacement.Length;i++)x.Displacement[i]=-50+(i-500)*.1;r=R4Math.Analyze(x,a);Require(r.BranchReversed&&r.P5.Has&&!r.P10.Has,"first loading branch");x.Time[10]=x.Time[9];bool refused=false;try{R4Math.Analyze(x,a);}catch(InvalidDataException){refused=true;}Require(refused,"duplicate time");
      a.ODControlled=true;a.OD=820;a.Id=double.NaN;r=R4Math.Analyze(Synthetic(90,.08,0),a);Require(r.P5.Has&&Math.Abs(r.P5.PS-250)<.0001,"OD geometry");
    }
  }
}
