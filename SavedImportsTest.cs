using System;
using System.IO;
using System.Collections.Generic;
namespace PipeLab {
  static class SavedImportsTest {
    static void Check(bool pass,string test){if(!pass)throw new Exception("Autoimport: "+test);}
    public static void Run(string fixture){
      string baseDir=Path.Combine(Path.GetTempPath(),"klab-import-test-"+Guid.NewGuid().ToString("N"));
      Directory.CreateDirectory(baseDir);
      try{
        string inbox=Path.Combine(baseDir,"inbox"), vault=Path.Combine(baseDir,"vault");
        Directory.CreateDirectory(inbox);
        string first=Path.Combine(inbox,"SYNTHETIC.txt");
        File.Copy(fixture,first);
        File.WriteAllText(Path.Combine(inbox,"not-a-test.txt"),"unrelated text\n");
        File.Copy(fixture,Path.Combine(inbox,"._ignored.txt"));
        SavedImports a=new SavedImports(vault);List<string> msg=new List<string>();
        DateTime t=new DateTime(2026,12,25,0,0,0,DateTimeKind.Utc);
        Check(a.Scan(inbox,t,msg)==0&&a.List().Length==0,"first observation");
        Check(a.Scan(inbox,t.AddSeconds(4),msg)==0,"waiting stable");
        Check(a.Scan(inbox,t.AddSeconds(6),msg)==1&&a.List().Length==1,"synthetic TXT import");
        TxtArchive parsed=TxtArchive.Read(a.List()[0]);
        Check(parsed.Curve.Time.Length==5&&Math.Abs(parsed.Curve.Peak-4.0)<1e-8,"synthetic values");
        Check(File.Exists(first)&&File.ReadAllBytes(first).Length==File.ReadAllBytes(fixture).Length,"source unchanged");
        byte[] original=File.ReadAllBytes(fixture), source=File.ReadAllBytes(first);
        for(int i=0;i<original.Length;i++)Check(original[i]==source[i],"byte-for-byte source preservation");
        File.Copy(first,Path.Combine(inbox,"duplicate.txt"));
        Check(a.Scan(inbox,t.AddSeconds(12),msg)==0,"duplicate initial");
        Check(a.Scan(inbox,t.AddSeconds(18),msg)==0&&a.List().Length==1,"duplicate by SHA256");
        SavedImports again=new SavedImports(vault);
        Check(again.List().Length==1&&again.Scan(inbox,t.AddSeconds(24),msg)==0&&again.Scan(inbox,t.AddSeconds(30),msg)==0,"reopen archive and dedupe");
        string growing=Path.Combine(inbox,"growing.txt");
        byte[] content=File.ReadAllBytes(first);
        using(FileStream f=File.Create(growing)){f.Write(content,0,100);}
        a.Scan(inbox,t.AddSeconds(36),msg);
        File.WriteAllBytes(growing,content);
        Check(a.Scan(inbox,t.AddSeconds(42),msg)==0,"changed snapshot delay");
        Check(a.Scan(inbox,t.AddSeconds(48),msg)==0&&a.List().Length==1,"changed snapshot dedupe");
        Check(msg.Exists(delegate(string s){return s.Contains("not-a-test.txt");}),"malformed export skipped");
        bool blocked=false;try{a.Scan(vault,t.AddSeconds(60),msg);}catch(InvalidOperationException){blocked=true;}
        Check(blocked,"vault not source");
        File.WriteAllText(Path.Combine(inbox,"MaxTest.exe"),"dummy");blocked=false;
        try{a.Scan(inbox,t.AddSeconds(60),msg);}catch(InvalidOperationException){blocked=true;}
        Check(blocked,"working folder rejected");
      }finally{Directory.Delete(baseDir,true);}
    }
  }
}
