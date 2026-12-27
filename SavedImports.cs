using System;
using System.IO;
using System.Collections.Generic;
using System.Security.Cryptography;

namespace PipeLab {
  // Only user-selected exported TXT files. Never opens MaxTest DB or hardware.
  sealed class SavedImports {
    public readonly string Root;
    sealed class Observation {
      public long Length, Ticks;
      public DateTime Seen;
    }
    readonly Dictionary<string,Observation> pending=new Dictionary<string,Observation>(StringComparer.OrdinalIgnoreCase);
    int rotation=0;
    readonly Dictionary<string,Observation> handled=new Dictionary<string,Observation>(StringComparer.OrdinalIgnoreCase);
    public SavedImports(string root){Root=Path.GetFullPath(root);Directory.CreateDirectory(Root);}
    public static bool Candidate(string path){
      return !Path.GetFileName(path).StartsWith(".") && Path.GetExtension(path).Equals(".txt",StringComparison.OrdinalIgnoreCase);
    }
    static bool Same(Observation a,Observation b){return a.Length==b.Length&&a.Ticks==b.Ticks;}
    static string Hash(byte[] bytes){using(SHA256 h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
    public string[] List(){
      List<string> paths=new List<string>();
      foreach(string dir in Directory.GetDirectories(Root)){
        string name=Path.GetFileName(dir);
        if(name.Length!=64||!System.Text.RegularExpressions.Regex.IsMatch(name,"^[0-9a-f]{64}$"))continue;
        foreach(string p in Directory.GetFiles(dir))if(Candidate(p))paths.Add(p);
      }
      paths.Sort(StringComparer.OrdinalIgnoreCase);return paths.ToArray();
    }
    public void Reset(){pending.Clear();handled.Clear();rotation=0;}
    public int Scan(string folder,DateTime now,List<string> messages){
      if(!Directory.Exists(folder))throw new DirectoryNotFoundException("Папка экспорта недоступна.");
      string root=Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
      if(root.Equals(Root.TrimEnd(Path.DirectorySeparatorChar),StringComparison.OrdinalIgnoreCase)||root.StartsWith(Root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Выберите отдельную папку экспорта MaxTest.");
      if(File.Exists(Path.Combine(folder,"MaxTest.exe")))throw new InvalidOperationException("Нельзя выбирать рабочую папку MaxTest. Создайте отдельную папку экспорта.");
      string[] files=Directory.GetFiles(folder);Array.Sort(files,StringComparer.OrdinalIgnoreCase);
      if(files.Length>2000)throw new InvalidOperationException("Слишком много файлов. Выберите отдельную папку экспортов TXT (до 2000 файлов).");
      int added=0, attempted=0;
      List<string> seen=new List<string>();
      int start=files.Length==0?0:rotation%files.Length;
      for(int index=0;index<files.Length;index++){
        string f=files[(start+index)%files.Length];
        if(!Candidate(f))continue;seen.Add(f);
        try{
          FileInfo info=new FileInfo(f);
          Observation o=new Observation();o.Length=info.Length;o.Ticks=info.LastWriteTimeUtc.Ticks;o.Seen=now;
          Observation old;
          if(handled.TryGetValue(f,out old)&&Same(old,o))continue;
          if(!pending.TryGetValue(f,out old)||!Same(old,o)){pending[f]=o;continue;}
          if((now-old.Seen).TotalSeconds<5||attempted>=4)continue;
          attempted++;rotation=(start+index+1)%files.Length;
          if(o.Length<=0||o.Length>8L*1024*1024){handled[f]=o;messages.Add(Path.GetFileName(f)+": пустой или слишком большой TXT.");continue;}
          byte[] bytes=new byte[(int)o.Length];
          using(FileStream read=new FileStream(f,FileMode.Open,FileAccess.Read,FileShare.Read)){
            if(read.Length!=o.Length)continue;
            int offset=0;while(offset<bytes.Length){int n=read.Read(bytes,offset,bytes.Length-offset);if(n==0)break;offset+=n;}
            if(offset!=bytes.Length||read.Length!=o.Length)continue;
          }
          FileInfo after=new FileInfo(f);
          if(!after.Exists||after.Length!=o.Length||after.LastWriteTimeUtc.Ticks!=o.Ticks)continue;
          string hash=Hash(bytes), final=Path.Combine(Root,hash);
          if(Directory.Exists(final)){handled[f]=o;continue;}
          string temp=Path.Combine(Root,".tmp-"+Guid.NewGuid().ToString("N"));
          Directory.CreateDirectory(temp);
          try{
            string staged=Path.Combine(temp,Path.GetFileName(f));
            File.WriteAllBytes(staged,bytes);
            TxtArchive.Read(staged); // validate snapshot, not live source
            Directory.Move(temp,final);
            added++;handled[f]=o;messages.Add(Path.GetFileName(f)+": сохранена проверенная по формату копия.");
          }catch(InvalidDataException ex){handled[f]=o;messages.Add(Path.GetFileName(f)+": пропущен; "+ex.Message);}
          finally{if(Directory.Exists(temp))Directory.Delete(temp,true);}
        }catch(IOException ex){messages.Add(Path.GetFileName(f)+": чтение отложено; "+ex.Message);}
        catch(UnauthorizedAccessException ex){messages.Add(Path.GetFileName(f)+": нет доступа; "+ex.Message);}
        catch(ArgumentException ex){pending.Remove(f);messages.Add(Path.GetFileName(f)+": не удалось прочитать; "+ex.Message);}
      }
      HashSet<string> present=new HashSet<string>(seen,StringComparer.OrdinalIgnoreCase);
      foreach(string f in new List<string>(pending.Keys))if(!present.Contains(f))pending.Remove(f);
      foreach(string f in new List<string>(handled.Keys))if(!present.Contains(f))handled.Remove(f);
      return added;
    }
  }
}
