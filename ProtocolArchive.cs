using System;
using System.IO;
using System.Text;
using System.Globalization;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Xml;
using System.Windows.Forms;
using System.Drawing;
namespace PipeLab {
  // Immutable file snapshots of saved lab reports. No communication with the test machine.
  public sealed class ProtocolRecord {
    public string Id, Created, Sample, Batch, Operator, Method, TestDate, Decision, PS, Criterion, SourceName, SourceHash, ReportHash;
  }
  sealed class ProtocolArchive {
    public readonly string Root;
    readonly JavaScriptSerializer json=new JavaScriptSerializer();
    static readonly UTF8Encoding Utf8=new UTF8Encoding(true);
    static string Digest(byte[] b){using(SHA256 h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(b)).Replace("-","").ToLowerInvariant();}
    public ProtocolArchive(string root){Root=Path.GetFullPath(root);Directory.CreateDirectory(Root);}
    string Folder(string id){if(String.IsNullOrEmpty(id)||!Regex.IsMatch(id,"^[a-f0-9]{64}$"))throw new InvalidDataException("Некорректный идентификатор протокола.");return Path.Combine(Root,id);}
    static byte[] Snapshot(string path){
      using(FileStream f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
        if(f.Length<=0||f.Length>8L*1024*1024)throw new InvalidDataException("Файл отсутствует, пуст или больше 8 МБ.");
        byte[] b=new byte[(int)f.Length];int n=0;while(n<b.Length){int k=f.Read(b,n,b.Length-n);if(k<=0)throw new IOException("Файл изменился при чтении.");n+=k;}
        if(f.Length!=b.Length)throw new IOException("Файл изменился при чтении.");return b;
      }
    }
    static string Fmt(double value){return value.ToString("0.###",CultureInfo.GetCultureInfo("ru-RU"));}
    public ProtocolRecord Save(WizardInput input,WizardResult result,string report){
      if(String.IsNullOrEmpty(input.SourcePath)||String.IsNullOrEmpty(input.SourceHash))throw new InvalidOperationException("Для журнала выберите исходный TXT. Черновик без записи можно экспортировать отдельно.");
      byte[] source=Snapshot(input.SourcePath);string sourceHash=Digest(source);
      if(sourceHash!=input.SourceHash)throw new InvalidDataException("Исходный TXT изменился после выбора. Откройте его заново; протокол не сохранён.");
      if(String.IsNullOrEmpty(report)||report.Length>160000)throw new InvalidDataException("Неверный размер рабочего протокола.");
      byte[] reportBytes=Encoding.UTF8.GetBytes(report);string reportHash=Digest(reportBytes),id=reportHash,final=Folder(id);
      if(Directory.Exists(final)){ProtocolRecord existing=Load(id);ReadProtocol(existing);ReadSource(existing);return existing;}
      var entry=new ProtocolRecord();entry.Id=id;entry.Created=DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ",CultureInfo.InvariantCulture);
      entry.Sample=input.Sample;entry.Batch=input.Batch;entry.Operator=input.Operator;entry.Method=input.Method;entry.TestDate=input.SourceDate;entry.Decision=result.Decision;
      entry.PS=result.HasPS?Fmt(result.PS):"";entry.Criterion=input.MinPS>0?Fmt(input.MinPS):"";entry.SourceName=Path.GetFileName(input.SourcePath);entry.SourceHash=sourceHash;entry.ReportHash=reportHash;
      string temp=Path.Combine(Root,".tmp-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(temp);
      try{
        string raw=Path.Combine(temp,"source.txt");File.WriteAllBytes(raw,source);
        TxtArchive archived=TxtArchive.Read(raw);
        if(result.CanCompare&&!WizardReview.Matches(archived,input))throw new InvalidDataException("Идентификаторы архивной копии не совпадают с карточкой.");
        File.WriteAllBytes(Path.Combine(temp,"protocol.txt"),reportBytes);
        byte[] metadata=Encoding.UTF8.GetBytes(json.Serialize(entry));File.WriteAllBytes(Path.Combine(temp,"record.json"),metadata);File.WriteAllText(Path.Combine(temp,"record.sha256"),Digest(metadata),Encoding.ASCII);
        Directory.Move(temp,final);
      }finally{if(Directory.Exists(temp))Directory.Delete(temp,true);}
      return Load(id);
    }
    public ProtocolRecord Load(string id){
      string dir=Folder(id);byte[] meta=Snapshot(Path.Combine(dir,"record.json"));
      if(meta.Length>65536)throw new InvalidDataException("Слишком большой файл записи.");
      if(Digest(meta)!=File.ReadAllText(Path.Combine(dir,"record.sha256"),Encoding.ASCII).Trim())throw new InvalidDataException("Изменены метаданные протокола.");
      ProtocolRecord r=json.Deserialize<ProtocolRecord>(Encoding.UTF8.GetString(meta).TrimStart('\uFEFF'));
      if(r==null||r.Id!=id||r.ReportHash!=id||!Regex.IsMatch(r.SourceHash??"","^[a-f0-9]{64}$"))throw new InvalidDataException("Повреждена карточка протокола.");
      return r;
    }
    public string ReadProtocol(ProtocolRecord r){
      byte[] b=Snapshot(Path.Combine(Folder(r.Id),"protocol.txt"));
      if(Digest(b)!=r.ReportHash)throw new InvalidDataException("Изменена контрольная сумма протокола.");
      return Encoding.UTF8.GetString(b);
    }
    public TxtArchive ReadSource(ProtocolRecord r){
      string p=Path.Combine(Folder(r.Id),"source.txt");
      byte[] b=Snapshot(p);if(Digest(b)!=r.SourceHash)throw new InvalidDataException("Изменена контрольная сумма TXT.");
      // TxtArchive reads only a private archive copy. Re-check after parsing.
      TxtArchive t=TxtArchive.Read(p);
      if(WizardReview.Hash(p)!=r.SourceHash)throw new InvalidDataException("TXT изменился при проверке.");
      return t;
    }
    public List<ProtocolRecord> List(out int invalid){
      invalid=0;List<ProtocolRecord> entries=new List<ProtocolRecord>();
      foreach(string d in Directory.GetDirectories(Root)){
        string id=Path.GetFileName(d);if(!Regex.IsMatch(id,"^[a-f0-9]{64}$"))continue;
        try{ProtocolRecord r=Load(id);ReadProtocol(r);entries.Add(r);}
        catch(Exception){invalid++;}
      }
      entries.Sort(delegate(ProtocolRecord a,ProtocolRecord b){return String.CompareOrdinal(b.Created,a.Created);});
      return entries;
    }
    public static bool Match(ProtocolRecord r,string term){
      if(String.IsNullOrEmpty(term))return true;
      string s=String.Join(" ",new string[]{r.Created,r.Sample,r.Batch,r.Operator,r.Method,r.TestDate,r.Decision,r.SourceName,r.SourceHash});
      return s.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0;
    }
    static void Cell(XmlWriter w,string s){w.WriteStartElement("Cell","urn:schemas-microsoft-com:office:spreadsheet");w.WriteStartElement("Data","urn:schemas-microsoft-com:office:spreadsheet");w.WriteAttributeString("ss","Type","urn:schemas-microsoft-com:office:spreadsheet","String");w.WriteString(s??"");w.WriteEndElement();w.WriteEndElement();}
    public static void Export(string path,List<ProtocolRecord> entries){
      XmlWriterSettings cfg=new XmlWriterSettings();cfg.Indent=true;cfg.Encoding=Utf8;
      using(XmlWriter w=XmlWriter.Create(path,cfg)){
        string ns="urn:schemas-microsoft-com:office:spreadsheet";w.WriteStartDocument();w.WriteStartElement("Workbook",ns);w.WriteAttributeString("xmlns","ss",null,ns);w.WriteStartElement("Worksheet",ns);w.WriteAttributeString("ss","Name",ns,"Журнал ОТК");w.WriteStartElement("Table",ns);
        w.WriteStartElement("Row",ns);foreach(string s in new string[]{"Архив UTC","Дата испытания","Образец","Партия","Оператор","Метод","Результат","PS, кПа","Критерий, кПа","Источник","SHA256"})Cell(w,s);w.WriteEndElement();
        foreach(ProtocolRecord r in entries){w.WriteStartElement("Row",ns);foreach(string s in new string[]{r.Created,r.TestDate,r.Sample,r.Batch,r.Operator,r.Method,r.Decision,r.PS,r.Criterion,r.SourceName,r.SourceHash})Cell(w,s);w.WriteEndElement();}
        w.WriteEndElement();w.WriteEndElement();w.WriteEndElement();w.WriteEndDocument();
      }
    }
    public static void SelfTest(string actual){
      string tmp=Path.Combine(Path.GetTempPath(),"PipeLab-test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(tmp);
      try{
        string copy=Path.Combine(tmp,"input.txt");File.Copy(actual,copy);
        WizardInput a=new WizardInput();a.SourcePath=copy;a.SourceHash=WizardReview.Hash(copy);a.Sample="SYNTHETIC-DEMO";a.Batch="TEST";a.Operator="Тест";a.Method="ASTM D2412-21";a.DN=400;a.ID=402;a.Length=300;a.Wall=5;a.Temperature=10;a.SourceDate="01/01/2099";a.Force5=2.2;a.MinPS=200;
        WizardResult result=WizardReview.Evaluate(a);
        ProtocolArchive st=new ProtocolArchive(Path.Combine(tmp,"archive"));string report="РАБОЧИЙ ПРОТОКОЛ / НЕ СЕРТИФИКАТ\n"+result.Decision;
        ProtocolRecord r=st.Save(a,result,report),again=st.Save(a,result,report);int invalid;
        if(again.Id!=r.Id||st.List(out invalid).Count!=1||invalid!=0||st.ReadProtocol(r)!=report||st.ReadSource(r).Curve.Time.Length!=5||!Match(r,"TEST")||Match(r,"xxx"))throw new Exception("Protocol archive roundtrip");
        File.AppendAllText(copy,"modified");bool rejected=false;try{st.Save(a,result,report+"changed");}catch(InvalidDataException){rejected=true;}if(!rejected)throw new Exception("Changed origin accepted");
        string xml=Path.Combine(tmp,"export.xml");Export(xml,st.List(out invalid));XmlDocument x=new XmlDocument();x.Load(xml);if(x.DocumentElement.LocalName!="Workbook")throw new Exception("Register export");
        File.AppendAllText(Path.Combine(st.Folder(r.Id),"source.txt"),"changed");rejected=false;try{st.ReadSource(r);}catch(InvalidDataException){rejected=true;}if(!rejected)throw new Exception("Source tampering not flagged");
        File.AppendAllText(Path.Combine(st.Folder(r.Id),"record.json"),"changed");if(st.List(out invalid).Count!=0||invalid!=1)throw new Exception("Metadata tampering not flagged");
      }finally{Directory.Delete(tmp,true);}
    }
  }
  sealed class ProtocolRegisterPanel : UserControl {
    readonly ProtocolArchive store;readonly Action<TxtArchive,string> graph;readonly TextBox query=new TextBox(),preview=new TextBox();
    readonly DataGridView grid=new DataGridView();readonly Label status=new Label();List<ProtocolRecord> filtered=new List<ProtocolRecord>();
    public ProtocolRegisterPanel(ProtocolArchive archive,Action<TxtArchive,string> open){
      store=archive;graph=open;Dock=DockStyle.Fill;Padding=new Padding(10);
      Label title=new Label();title.Dock=DockStyle.Top;title.Height=48;title.Text="ЖУРНАЛ ОТК · сохранённые рабочие протоколы и копии исходных TXT\r\nНе сертификат партии. Каждая запись содержит SHA-256 источника и протокола.";
      FlowLayoutPanel buttons=new FlowLayoutPanel();buttons.Dock=DockStyle.Top;buttons.Height=75;buttons.AutoScroll=true;
      query.Width=250;Label l=new Label();l.Text="Поиск:";l.Width=52;l.Padding=new Padding(0,8,0,0);buttons.Controls.Add(l);buttons.Controls.Add(query);query.TextChanged+=delegate{RefreshRows();};
      buttons.Controls.Add(B("Обновить",delegate{RefreshRows();}));buttons.Controls.Add(B("График TXT",delegate{var r=Selected();graph(store.ReadSource(r),r.SourceName);}));
      buttons.Controls.Add(B("Экспорт протокола",delegate{var r=Selected();using(SaveFileDialog d=new SaveFileDialog()){d.Filter="Рабочий протокол|*.txt";d.FileName="OTK-"+r.Id.Substring(0,12)+".txt";if(d.ShowDialog()==DialogResult.OK)File.WriteAllText(d.FileName,store.ReadProtocol(r),new UTF8Encoding(true));}}));
      buttons.Controls.Add(B("Excel XML",delegate{using(SaveFileDialog d=new SaveFileDialog()){d.Filter="Excel XML|*.xml";d.FileName="Журнал-ОТК.xml";if(d.ShowDialog()==DialogResult.OK)ProtocolArchive.Export(d.FileName,filtered);}}));
      buttons.Controls.Add(B("Путь архива",delegate{MessageBox.Show(store.Root+"\r\nСкопируйте папку целиком для резервного хранения; не изменяйте записи. Контрольные суммы обнаруживают изменения, но не являются электронной подписью.","Локальный архив");}));
      grid.Dock=DockStyle.Fill;grid.ReadOnly=true;grid.AllowUserToAddRows=false;grid.AllowUserToDeleteRows=false;grid.MultiSelect=false;grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;grid.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells;
      foreach(string s in new string[]{"Дата испытания","Образец","Партия","Оператор","Метод","Результат","PS, кПа"})grid.Columns.Add(s,s);
      grid.SelectionChanged+=delegate{try{if(grid.CurrentRow!=null&&grid.CurrentRow.Tag is ProtocolRecord)preview.Text=store.ReadProtocol((ProtocolRecord)grid.CurrentRow.Tag);}catch(Exception e){preview.Text=e.Message;}};
      preview.Dock=DockStyle.Bottom;preview.Height=190;preview.Multiline=true;preview.ReadOnly=true;preview.ScrollBars=ScrollBars.Vertical;status.Dock=DockStyle.Bottom;status.Height=28;
      Controls.Add(grid);Controls.Add(preview);Controls.Add(status);Controls.Add(buttons);Controls.Add(title);RefreshRows();
    }
    Button B(string s,Action a){Button b=new Button();b.AutoSize=true;b.Text=s;b.Click+=delegate{try{a();}catch(Exception e){MessageBox.Show(e.Message,"Журнал ОТК",MessageBoxButtons.OK,MessageBoxIcon.Warning);}};return b;}
    ProtocolRecord Selected(){if(grid.CurrentRow==null||!(grid.CurrentRow.Tag is ProtocolRecord))throw new InvalidOperationException("Выберите протокол.");return (ProtocolRecord)grid.CurrentRow.Tag;}
    public void RefreshRows(){
      try{int bad;filtered=new List<ProtocolRecord>();grid.Rows.Clear();preview.Clear();foreach(ProtocolRecord r in store.List(out bad)){if(!ProtocolArchive.Match(r,query.Text.Trim()))continue;filtered.Add(r);int n=grid.Rows.Add(r.TestDate,r.Sample,r.Batch,r.Operator,r.Method,r.Decision,r.PS);grid.Rows[n].Tag=r;}status.Text="Записей: "+filtered.Count+" | Повреждённых записей (не показаны): "+bad;}
      catch(Exception e){status.Text=e.Message;}
    }
  }
}
