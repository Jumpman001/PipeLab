using System;
using System.IO;
using System.Text;
using System.Globalization;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Printing;
using System.Windows.Forms;
using System.Xml;
using System.Web.Script.Serialization;

namespace PipeLab {
  sealed class Series {
    public string Id;
    public double[] Time, Force, Extension, Displacement, Stress, Strain;
    public double Peak { get { double x=Force[0]; foreach(double v in Force) if(v>x)x=v; return x; } }
    public double Duration { get { return Time[Time.Length-1]-Time[0]; } }
    static double Parse(string s) {
      double d; if(!double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out d)||double.IsNaN(d)||double.IsInfinity(d)) throw new InvalidDataException("Некорректное число: "+s); return d;
    }
    static double[][] ReadPairs(string p) {
      if(new FileInfo(p).Length>8*1024*1024) throw new InvalidDataException("Файл превышает 8 МБ.");
      List<double> a=new List<double>(), b=new List<double>();
      foreach(string line in File.ReadAllLines(p)) {
        if(line.Trim().Length==0) continue;
        string[] s=line.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
        if(s.Length!=2) throw new InvalidDataException("Ожидаются две колонки: "+Path.GetFileName(p));
        a.Add(Parse(s[0]));b.Add(Parse(s[1])); if(a.Count>200000)throw new InvalidDataException("Слишком много точек.");
      }
      if(a.Count==0)throw new InvalidDataException("Файл пуст."); return new double[][]{a.ToArray(),b.ToArray()};
    }
    static void Match(double[] a,double[] b,string label) {
      if(a.Length!=b.Length)throw new InvalidDataException("Количество точек не совпадает: "+label);
      for(int i=0;i<a.Length;i++) if(Math.Abs(a[i]-b[i])>1e-8)throw new InvalidDataException("Каналы не совпадают: "+label+", строка "+(i+1));
    }
    static string Channel(string dir,string id,string ext) {
      string p=Path.Combine(dir,id+"."+ext);
      if(File.Exists(p))return p;
      p=Path.Combine(dir,id+"."+ext.ToLowerInvariant());return File.Exists(p)?p:null;
    }
    public static bool IsArchiveFile(string path) {
      string name=Path.GetFileName(path);
      return !name.StartsWith(".") && Path.GetExtension(name).Equals(".LT",StringComparison.OrdinalIgnoreCase);
    }
    public static string[] ArchiveFiles(string folder) {
      List<string> files=new List<string>();
      foreach(string file in Directory.GetFiles(folder))if(IsArchiveFile(file))files.Add(file);
      string[] result=files.ToArray();Array.Sort(result,StringComparer.OrdinalIgnoreCase);return result;
    }
    public static Series Load(string path) {
      if(Path.GetFileName(path).StartsWith("."))throw new InvalidDataException("Служебный файл macOS. Выберите измерение без точки в начале имени.");
      string dir=Path.GetDirectoryName(Path.GetFullPath(path)), id=Path.GetFileNameWithoutExtension(path);
      string lt=Channel(dir,id,"LT");if(lt==null)throw new InvalidDataException("Нужен файл .LT с тем же номером.");
      double[][] q=ReadPairs(lt);
      Series s=new Series();s.Id=id;s.Time=q[0];s.Force=q[1];
      for(int i=1;i<s.Time.Length;i++)if(s.Time[i]<s.Time[i-1])throw new InvalidDataException("Время убывает.");
      string ld=Channel(dir,id,"LD"),le=Channel(dir,id,"LE"),et=Channel(dir,id,"ET");
      if(ld!=null){ q=ReadPairs(ld);Match(s.Force,q[1],"LD");s.Displacement=q[0];}
      if(le!=null){ q=ReadPairs(le);Match(s.Force,q[1],"LE");s.Extension=q[0];}
      if(et!=null){ q=ReadPairs(et);Match(s.Time,q[0],"ET");if(s.Extension!=null)Match(s.Extension,q[1],"LE/ET");else s.Extension=q[1];}
      return s;
    }
    public void Export(string path) {
      using(StreamWriter w=new StreamWriter(path,false,new UTF8Encoding(true))) {
        bool all=Stress!=null&&Strain!=null;
        w.WriteLine("Время, с;Усилие, кН;Удлинение, мм;Перемещение, мм"+(all?";Stress (исх.);Strain (исх.)":""));
        for(int i=0;i<Time.Length;i++) w.WriteLine(F(Time[i])+";"+F(Force[i])+";"+(Extension==null?"":F(Extension[i]))+";"+(Displacement==null?"":F(Displacement[i]))+(all?";"+F(Stress[i])+";"+F(Strain[i]):""));
      }
    }
    static string F(double d){return d.ToString("0.########",CultureInfo.GetCultureInfo("ru-RU"));}
  }
  // ASTM D2412-21, sections 3, 7, 9-11. Pure post-processing, not a controller.
  static class Astm {
    public static double MinimumLength(double nominalMm) {
      RequirePositive(nominalMm,"Номинальный диаметр");
      return nominalMm>1524.0?Math.Round((0.2*nominalMm)/25.4,MidpointRounding.AwayFromZero)*25.4:Math.Min(3*nominalMm,304.8);
    }
    public static double Deflection(double idMm,double pct) {
      RequirePositive(idMm,"Внутренний диаметр");
      if(pct!=5.0&&pct!=10.0)throw new ArgumentOutOfRangeException("pct");
      return idMm*pct/100.0;
    }
    public static double PipeStiffness(double loadKn,double lengthMm,double deflectionMm) {
      RequirePositive(loadKn,"Измеренная нагрузка");RequirePositive(lengthMm,"Длина");RequirePositive(deflectionMm,"Прогиб");
      return 1000000.0*loadKn/(lengthMm*deflectionMm);
    }
    public static void RequirePositive(double d,string label) {
      if(double.IsNaN(d)||double.IsInfinity(d)||d<=0||d>1000000)throw new ArgumentException(label+": требуется положительное конечное значение.");
    }
  }
  sealed class Plot : Control {
    public Series Data; public int Mode; public int Point;
    public Plot(){DoubleBuffered=true;BackColor=Color.White;ResizeRedraw=true;Font=new Font("Segoe UI",9);}
    protected override void OnPaint(PaintEventArgs e) {
      base.OnPaint(e); Graphics g=e.Graphics;g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
      if(Data==null){g.DrawString("Выберите запись, чтобы увидеть график.",Font,Brushes.Gray,20,20);return;}
      double[] x=Mode==0||Mode==1?Data.Time:Mode==2?Data.Extension:Data.Displacement, y=Mode==1?Data.Extension:Data.Force;
      if(x==null||y==null){g.DrawString("Канал отсутствует в записи.",Font,Brushes.Gray,20,20);return;}
      RectangleF r=new RectangleF(65,20,Math.Max(1,Width-88),Math.Max(1,Height-65));
      double xmin=x[0],xmax=x[0],ymin=y[0],ymax=y[0];for(int i=1;i<x.Length;i++){xmin=Math.Min(xmin,x[i]);xmax=Math.Max(xmax,x[i]);ymin=Math.Min(ymin,y[i]);ymax=Math.Max(ymax,y[i]);}
      if(xmax==xmin)xmax=xmin+1;if(ymax==ymin)ymax=ymin+1;
      using(Pen grid=new Pen(Color.FromArgb(222,231,237))) {
        for(int i=0;i<=5;i++){float a=r.Left+r.Width*i/5,b=r.Bottom-r.Height*i/5;g.DrawLine(grid,a,r.Top,a,r.Bottom);g.DrawLine(grid,r.Left,b,r.Right,b);g.DrawString((xmin+(xmax-xmin)*i/5).ToString("0.###"),Font,Brushes.DimGray,a-15,r.Bottom+5);g.DrawString((ymin+(ymax-ymin)*i/5).ToString("0.###"),Font,Brushes.DimGray,0,b-7);}
      }
      g.DrawRectangle(Pens.SlateGray,r.X,r.Y,r.Width,r.Height);
      using(Pen line=new Pen(Color.FromArgb(0,115,107),2)) {
        int stride=Math.Max(1,x.Length/12000);PointF prev=At(x[0],y[0],r,xmin,xmax,ymin,ymax);
        for(int i=stride;i<x.Length;i+=stride){PointF p=At(x[i],y[i],r,xmin,xmax,ymin,ymax);g.DrawLine(line,prev,p);prev=p;}
        g.DrawLine(line,prev,At(x[x.Length-1],y[y.Length-1],r,xmin,xmax,ymin,ymax));
      }
      int j=Math.Max(0,Math.Min(Point,x.Length-1));PointF m=At(x[j],y[j],r,xmin,xmax,ymin,ymax);g.FillEllipse(Brushes.DarkCyan,m.X-4,m.Y-4,8,8);
      g.DrawString(Mode<2?"Время, с":Mode==2?"Удлинение, мм":"Перемещение, мм",Font,Brushes.DimGray,r.Left,r.Bottom+23);
      g.DrawString(Mode==1?"Удлинение, мм":"Усилие, кН",Font,Brushes.DimGray,r.Left,0);
    }
    static PointF At(double x,double y,RectangleF r,double xmin,double xmax,double ymin,double ymax){return new PointF(r.Left+(float)((x-xmin)/(xmax-xmin))*r.Width,r.Bottom-(float)((y-ymin)/(ymax-ymin))*r.Height);}
  }
  sealed class MainForm : Form {
    readonly Dictionary<string,TextBox> fields=new Dictionary<string,TextBox>();
    readonly string[] keys={"sample","batch","date","operator","pipe","method","dn","sn","pn","length","inner","wall","temperature","stiffness","unit","requirement","notes"};
    readonly string[] labels={"Номер образца","Партия","Дата испытания","Оператор","Материал","Стандарт и редакция","DN, мм","SN, Н/м²","PN","Длина образца, мм","Внутренний диаметр, мм","Толщина стенки, мм","Температура, °C","Результат (ручной ввод)","Единица результата","Требование методики","Примечание"};
    ListBox archive=new ListBox(); Plot plot=new Plot(); Label values=new Label(),stats=new Label(), status=new Label(); TrackBar slider=new TrackBar(); ComboBox mode=new ComboBox();
    DataGridView measurements=new DataGridView(); Series current; string currentSource=""; List<string> examples=new List<string>();
    static Color teal=Color.FromArgb(0,107,99), navy=Color.FromArgb(17,47,69);
    public MainForm() {
      Text="PipeLab 1.9.0 · Offline QC";MinimumSize=new Size(850,600);Size=new Size(1100,780);StartPosition=FormStartPosition.CenterScreen;
      Font=new Font("Segoe UI",10);BackColor=Color.FromArgb(244,247,250);
      Label banner=new Label();banner.Text="  PipeLab   |   Лаборатория стеклопластиковых труб";banner.Dock=DockStyle.Top;banner.Height=42;banner.BackColor=navy;banner.ForeColor=Color.White;banner.Font=new Font(Font.FontFamily,14,FontStyle.Bold);banner.TextAlign=ContentAlignment.MiddleLeft;
      status.Dock=DockStyle.Bottom;status.Height=30;status.Text="  Автономно · архив и ручной ввод · управление прессом отключено";status.ForeColor=teal;
      TabControl tabs=new TabControl();tabs.Dock=DockStyle.Fill;TabPage card=new TabPage("Карточка трубы"), curves=new TabPage("Графики MaxTest"), calc=new TabPage("Расчёт ASTM D2412-21"), db=new TabPage("Архив MDB"), sim=new TabPage("СИМУЛЯЦИЯ"), auto=new TabPage("Автоимпорт TXT"), ledger=new TabPage("Журнал ОТК");TabPage wizard=new TabPage("Мастер ОТК");
      ProtocolArchive protocolStore=new ProtocolArchive(Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PipeLab"),"Protocols"));
      ProtocolRegisterPanel register=new ProtocolRegisterPanel(protocolStore,delegate(TxtArchive t,string name){ShowSeries(t.Curve,name+" · архив ОТК");tabs.SelectedTab=curves;});
      wizard.Controls.Add(new WizardPanel(protocolStore,delegate{register.RefreshRows();tabs.SelectedTab=ledger;}));ledger.Controls.Add(register);
      tabs.TabPages.Add(wizard);tabs.TabPages.Add(ledger);tabs.TabPages.Add(auto);tabs.TabPages.Add(curves);tabs.TabPages.Add(db);tabs.TabPages.Add(card);tabs.TabPages.Add(calc);tabs.TabPages.Add(sim);
      Controls.Add(tabs);Controls.Add(status);Controls.Add(banner);
      SetupCard(card);SetupCurves(curves);SetupAstm(calc);SetupMdb(db,tabs,curves,card);SetupReplay(sim);auto.Controls.Add(new SavedImportsPanel(delegate(TxtArchive t){ShowSeries(t.Curve,t.Label()+" · копия экспорта");tabs.SelectedTab=curves;}));
      fields["date"].Text=DateTime.Today.ToString("dd.MM.yyyy");fields["pipe"].Text="Стеклопластик";
      string folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"examples");
      if(Directory.Exists(folder)){string[] paths=Series.ArchiveFiles(folder);foreach(string p in paths){examples.Add(p);archive.Items.Add(Path.GetFileNameWithoutExtension(p)+" (пример)");}if(archive.Items.Count>0)archive.SelectedIndex=archive.Items.Count-1;}
    }
    Button Button(string name,EventHandler action){Button b=new Button();b.Text=name;b.AutoSize=true;b.Height=34;b.Padding=new Padding(6,0,6,0);b.Click+=action;return b;}
    void SetupCard(TabPage page){
      Panel scroll=new Panel();scroll.Dock=DockStyle.Fill;scroll.AutoScroll=true;scroll.Padding=new Padding(14);
      FlowLayoutPanel buttons=new FlowLayoutPanel();buttons.Dock=DockStyle.Top;buttons.Height=42;buttons.Controls.Add(Button("Открыть",Open));buttons.Controls.Add(Button("Сохранить",Save));buttons.Controls.Add(Button("Печать / просмотр",Print));buttons.Controls.Add(Button("Новая карточка",delegate{if(MessageBox.Show("Очистить карточку?","Новая карточка",MessageBoxButtons.YesNo)==DialogResult.Yes){foreach(TextBox f in fields.Values)f.Clear();measurements.Rows.Clear();measurements.Rows.Add(5);fields["date"].Text=DateTime.Today.ToString("dd.MM.yyyy");}}));
      TableLayoutPanel table=new TableLayoutPanel();table.Dock=DockStyle.Top;table.AutoSize=true;table.ColumnCount=2;table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
      for(int i=0;i<keys.Length;i++){Panel cell=new Panel();cell.Height=58;cell.Dock=DockStyle.Fill;cell.Margin=new Padding(4);Label l=new Label();l.Text=labels[i];l.Dock=DockStyle.Top;l.Height=22;TextBox t=new TextBox();t.Dock=DockStyle.Top;fields.Add(keys[i],t);cell.Controls.Add(t);cell.Controls.Add(l);table.Controls.Add(cell,i%2,i/2);}
      measurements.Dock=DockStyle.Top;measurements.Height=184;measurements.AllowUserToAddRows=false;measurements.AllowUserToDeleteRows=false;measurements.RowHeadersVisible=false;measurements.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;
      foreach(string s in new string[]{"Время, с","Усилие, кН","Прогиб, мм","Деформация, %","Примечание"})measurements.Columns.Add("m"+measurements.Columns.Count,s);measurements.Rows.Add(5);
      Label notice=new Label();notice.Dock=DockStyle.Top;notice.Height=46;notice.Text="Ручные измерения. Автоматический расчёт SN и заключение о соответствии пока не реализованы.";notice.ForeColor=teal;
      scroll.Controls.Add(notice);scroll.Controls.Add(measurements);scroll.Controls.Add(table);scroll.Controls.Add(buttons);page.Controls.Add(scroll);
    }
    void SetupCurves(TabPage page){
      SplitContainer split=new SplitContainer();split.Size=new Size(1000,600);split.Dock=DockStyle.Fill;split.SplitterDistance=230;split.FixedPanel=FixedPanel.Panel1;
      archive.Dock=DockStyle.Fill;archive.SelectedIndexChanged+=delegate{if(archive.SelectedIndex>=0&&archive.SelectedIndex<examples.Count)Try(delegate{ShowSeries(Series.Load(examples[archive.SelectedIndex]),"Архивный пример");});};
      Button load=Button("Открыть TXT / LT / LD / LE / ET",delegate{using(OpenFileDialog d=new OpenFileDialog()){d.Filter="Файлы MaxTest|*.TXT;*.LT;*.LD;*.LE;*.ET|Все файлы|*.*";if(d.ShowDialog()==DialogResult.OK)Try(delegate{if(Path.GetExtension(d.FileName).Equals(".txt",StringComparison.OrdinalIgnoreCase)){TxtArchive t=TxtArchive.Read(d.FileName);ShowSeries(t.Curve,t.Label());}else ShowSeries(Series.Load(d.FileName),"Импорт из файла; единицы требуют сверки");});}});load.Dock=DockStyle.Top;load.Height=42;split.Panel1.Controls.Add(archive);split.Panel1.Controls.Add(load);
      FlowLayoutPanel top=new FlowLayoutPanel();top.Dock=DockStyle.Top;top.Height=80;top.WrapContents=true;
      mode.DropDownStyle=ComboBoxStyle.DropDownList;mode.Width=240;mode.Items.AddRange(new object[]{"Усилие от времени","Удлинение от времени","Усилие от удлинения","Усилие от перемещения"});mode.SelectedIndex=0;mode.SelectedIndexChanged+=delegate{plot.Mode=mode.SelectedIndex;plot.Invalidate();};
      top.Controls.Add(mode);top.Controls.Add(Button("Экспорт CSV",delegate{if(current==null)return;using(SaveFileDialog d=new SaveFileDialog()){d.Filter="CSV|*.csv";d.FileName=current.Id+".csv";if(d.ShowDialog()==DialogResult.OK)Try(delegate{current.Export(d.FileName);status.Text="  CSV сохранён.";});}}));
      top.Controls.Add(Button("Экспорт Excel XML",delegate{if(current==null)return;using(SaveFileDialog d=new SaveFileDialog()){d.Filter="Excel XML|*.xml";d.FileName=current.Id+".xml";if(d.ShowDialog()==DialogResult.OK)Try(delegate{SpreadsheetExport.Write(d.FileName,current,currentSource);status.Text="  Excel XML сохранён.";});}}));
      stats.Dock=DockStyle.Top;stats.Height=64;stats.ForeColor=navy;stats.Font=new Font(Font.FontFamily,12,FontStyle.Bold);
      slider.Dock=DockStyle.Bottom;slider.TickStyle=TickStyle.None;slider.ValueChanged+=delegate{UpdatePoint();};values.Dock=DockStyle.Bottom;values.Height=65;plot.Dock=DockStyle.Fill;
      split.Panel2.Controls.Add(plot);split.Panel2.Controls.Add(slider);split.Panel2.Controls.Add(values);split.Panel2.Controls.Add(stats);split.Panel2.Controls.Add(top);page.Controls.Add(split);
    }
    readonly DataGridView dbGrid=new DataGridView();
    readonly Label dbStatus=new Label();
    string curveRoot="";
    void SetupMdb(TabPage page,TabControl tabs,TabPage curves,TabPage card) {
      Panel panel=new Panel();panel.Dock=DockStyle.Fill;panel.Padding=new Padding(12);
      Label title=new Label();title.Dock=DockStyle.Top;title.Height=56;title.ForeColor=navy;
      title.Text="Архив MaxTest · только копии завершённых записей\r\nОтдельные старые результаты не являются подтверждёнными испытаниями текущего пресса.";
      FlowLayoutPanel buttons=new FlowLayoutPanel();buttons.Dock=DockStyle.Top;buttons.Height=88;buttons.WrapContents=true;buttons.AutoScroll=true;
      buttons.Controls.Add(Button("Открыть копию MDB",delegate{
        using(OpenFileDialog dlg=new OpenFileDialog()){
          dlg.Filter="Копия базы MaxTest|*.mdb";dlg.CheckFileExists=true;
          if(dlg.ShowDialog()!=DialogResult.OK)return;
          if(MessageBox.Show("Выбрана отдельная копия базы, а не файл работающего MaxTest?","Чтение архива",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
          Try(delegate{
            dbGrid.Rows.Clear();
            dbStatus.Text="Читаем копию…";
            ArchiveReadResult result=MdbArchive.ReadCopy(dlg.FileName);
            curveRoot=Path.Combine(Path.GetDirectoryName(dlg.FileName),"Curve");
            foreach(ArchivedTest row in result.Rows){
              int i=dbGrid.Rows.Add(row.Table,row.CurveId,row.Get("SampleID"),row.Get("TestDate"),row.IsIso?row.Get("DN"):row.Get("Nominal diameter"),row.IsIso?row.Get("length"):row.Get("L"),row.IsIso?row.Get("Force"):row.Get("F"),row.IsIso?row.Get("So"):row.Get("PS"),row.Get("TestFlag"));
              dbGrid.Rows[i].Tag=row;
            }
            dbStatus.Text="Таблиц: "+result.TableCount+" | методов: "+result.MethodNames.Count+" | записей: "+result.Rows.Count+(result.Truncated?" (ограничено 2000 на метод)":"")+"\r\nПапка кривых: "+curveRoot;
            if(result.MethodNames.Count==0)dbStatus.Text+="\r\nПоддерживаемые таблицы ISO Ringstiffness / ASTM2412 не обнаружены.";
          });
        }
      }));
      buttons.Controls.Add(Button("Выбрать папку Curve",delegate{
        using(FolderBrowserDialog dlg=new FolderBrowserDialog()){
          dlg.Description="Выберите папку Curve в отдельной копии архива MaxTest";
          if(Directory.Exists(curveRoot))dlg.SelectedPath=curveRoot;
          if(dlg.ShowDialog()==DialogResult.OK){curveRoot=dlg.SelectedPath;dbStatus.Text="Папка кривых: "+curveRoot;}
        }
      }));
      buttons.Controls.Add(Button("Открыть график записи",delegate{
        Try(delegate{
          if(dbGrid.CurrentRow==null||!(dbGrid.CurrentRow.Tag is ArchivedTest))throw new InvalidOperationException("Выберите запись.");
          ArchivedTest row=(ArchivedTest)dbGrid.CurrentRow.Tag;
          if(string.IsNullOrEmpty(curveRoot))throw new InvalidOperationException("Выберите папку Curve.");
          string file=row.CurveFile(curveRoot);
          if(!File.Exists(file))throw new FileNotFoundException("Кривая данной записи отсутствует (проверьте копию папки Curve). Ожидается: "+ArchivePath.RelativeCurve(row.CurveId));
          Series series=Series.Load(file);
          ShowSeries(series,"Архив MDB "+row.CurveId+" · источник не проверен");tabs.SelectedTab=curves;
        });
      }));
      buttons.Controls.Add(Button("Проверить запись",delegate{
        Try(delegate{
          ArchivedTest row=SelectedArchive();
          Series series=null;
          if(!string.IsNullOrEmpty(curveRoot)){
            string file=row.CurveFile(curveRoot);
            if(File.Exists(file))series=Series.Load(file);
          }
          dbStatus.Text=ArchiveDraft.Review(row,series);
        });
      }));
      buttons.Controls.Add(Button("Создать черновик карточки",delegate{
        Try(delegate{
          ArchivedTest row=SelectedArchive();
          Dictionary<string,string> next=ArchiveDraft.From(row);
          if(MessageBox.Show("Создать новую карточку из исторической записи? Несохранённые поля текущей карточки будут очищены. Значения PS/SN не переносятся автоматически.","Черновик",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
          foreach(string key in keys)fields[key].Text=next.ContainsKey(key)?next[key]:"";
          measurements.Rows.Clear();measurements.Rows.Add(5);
          foreach(TextBox f in astmFields.Values)f.Clear();
          astmResult.Text="Введите подтверждённые измерения; данные старого архива не являются новым испытанием.";
          tabs.SelectedTab=card;status.Text="  Черновик из архива; требуется сверка.";
        });
      }));
      dbStatus.Dock=DockStyle.Bottom;dbStatus.Height=82;dbStatus.ForeColor=teal;dbStatus.Text="Выберите копию .mdb и соответствующую папку Curve. Старые So/PS показываются только как текст источника.";
      dbGrid.Dock=DockStyle.Fill;dbGrid.ReadOnly=true;dbGrid.AllowUserToAddRows=false;dbGrid.AllowUserToDeleteRows=false;dbGrid.MultiSelect=false;dbGrid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;
      dbGrid.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells;
      foreach(string label in new string[]{"Таблица метода","CurveID","Образец","Дата","DN (исх.)","Длина (исх.)","Force/F (исх.)","So/PS (старое)","Флаг"})dbGrid.Columns.Add("c"+dbGrid.Columns.Count,label);
      panel.Controls.Add(dbGrid);panel.Controls.Add(dbStatus);panel.Controls.Add(buttons);panel.Controls.Add(title);page.Controls.Add(panel);
    }
    void SetupReplay(TabPage page) {
      Label title=new Label();title.Dock=DockStyle.Top;title.Height=72;title.ForeColor=Color.DarkRed;title.Font=new Font(Font.FontFamily,11,FontStyle.Bold);
      title.Text="СИМУЛЯЦИЯ · ТОЛЬКО АРХИВНАЯ ЗАПИСЬ\r\nНЕ ИСПЫТАНИЕ ПРЕССА. Оборудование и управление не подключены. Отчёт маркируется как симуляция.";
      FlowLayoutPanel buttons=new FlowLayoutPanel();buttons.Dock=DockStyle.Top;buttons.Height=52;buttons.AutoScroll=true;buttons.WrapContents=false;
      Label readout=new Label();readout.Dock=DockStyle.Bottom;readout.Height=64;readout.ForeColor=navy;
      readout.Text="Воспроизведение примера SYNTHETIC, 4 с. Не является текущими показаниями.";
      Plot graph=new Plot();graph.Dock=DockStyle.Fill;
      ProgressBar progress=new ProgressBar();progress.Dock=DockStyle.Bottom;progress.Height=20;
      System.Diagnostics.Stopwatch clock=new System.Diagnostics.Stopwatch();
      System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();timer.Interval=50;
      ReplaySession session=null;
      Button begin=null,pause=null,save=null;
      Action update=delegate{
        if(session==null)return;
        session.Advance(clock.Elapsed.TotalSeconds);
        Series x=session.Visible();
        if(x!=null){
          graph.Data=x;graph.Point=x.Time.Length-1;graph.Invalidate();progress.Maximum=session.Total;progress.Value=session.Count;
          int j=x.Time.Length-1;
          readout.Text="АРХИВ · "+session.SourceId+" · "+session.Count+"/"+session.Total+" · "+Metric(x.Time[j])+" с\r\nУсилие "+Metric(x.Force[j])+" кН    Удлинение "+(x.Extension==null?"—":Metric(x.Extension[j]))+" мм    Перемещение "+(x.Displacement==null?"—":Metric(x.Displacement[j]))+" мм";
        }
        if(session.Complete){timer.Stop();clock.Stop();readout.Text+="\r\nСИМУЛЯЦИЯ ЗАВЕРШЕНА. Не результат испытания.";pause.Text="Пауза";pause.Enabled=false;save.Enabled=true;begin.Enabled=true;}
      };
      timer.Tick+=delegate{try{update();}catch(Exception ex){timer.Stop();clock.Stop();begin.Enabled=true;pause.Enabled=false;save.Enabled=false;readout.Text="Реплей остановлен: "+ex.Message;}};
      begin=Button("Воспроизвести пример",delegate{Try(delegate{
        timer.Stop();clock.Reset();
        string file=Path.Combine(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"examples"),"SYNTHETIC.LT");
        session=new ReplaySession(Series.Load(file));progress.Maximum=session.Total;progress.Value=0;save.Enabled=false;pause.Enabled=true;pause.Text="Пауза";begin.Enabled=false;
        clock.Start();update();timer.Start();
      });});
      pause=Button("Пауза",delegate{if(session==null||session.Complete)return;if(clock.IsRunning){clock.Stop();timer.Stop();pause.Text="Продолжить реплей";}else{clock.Start();timer.Start();pause.Text="Пауза";}});
      buttons.Controls.Add(begin);buttons.Controls.Add(pause);
      buttons.Controls.Add(Button("Сброс реплея",delegate{
        timer.Stop();clock.Reset();session=null;graph.Data=null;graph.Invalidate();progress.Value=0;readout.Text="Симуляция сброшена.";pause.Enabled=false;pause.Text="Пауза";save.Enabled=false;begin.Enabled=true;
      }));
      save=Button("Сохранить СИМУЛЯЦИЮ",delegate{
        Try(delegate{
          if(session==null||!session.Complete)throw new InvalidOperationException("Нет завершённого реплея.");
          using(SaveFileDialog dlg=new SaveFileDialog()){
            dlg.Filter="CSV симуляции|*.csv";dlg.FileName="SIMULATION-"+session.SourceId+".csv";
            if(dlg.ShowDialog()==DialogResult.OK)session.ExportSimulation(dlg.FileName);
          }
        });
      });
      save.Enabled=false;pause.Enabled=false;buttons.Controls.Add(save);
      FormClosed+=delegate{timer.Stop();timer.Dispose();};
      page.Controls.Add(graph);page.Controls.Add(readout);page.Controls.Add(progress);page.Controls.Add(buttons);page.Controls.Add(title);
    }
    ArchivedTest SelectedArchive(){
      if(dbGrid.CurrentRow==null||!(dbGrid.CurrentRow.Tag is ArchivedTest))throw new InvalidOperationException("Выберите запись.");
      return (ArchivedTest)dbGrid.CurrentRow.Tag;
    }
    readonly Dictionary<string,TextBox> astmFields=new Dictionary<string,TextBox>();
    Label astmResult;
    void SetupAstm(TabPage page) {
      Panel scroll=new Panel();scroll.Dock=DockStyle.Fill;scroll.AutoScroll=true;scroll.Padding=new Padding(18);
      Label heading=new Label();heading.Dock=DockStyle.Top;heading.Height=56;heading.Text="ASTM D2412-21 · расчёт PS после испытания\r\nТолько ручной ввод фактических измерений. Не управляет оборудованием.";heading.Font=new Font(Font.FontFamily,12,FontStyle.Bold);heading.ForeColor=navy;
      FlowLayoutPanel buttons=new FlowLayoutPanel();buttons.Dock=DockStyle.Top;buttons.Height=46;
      buttons.Controls.Add(Button("Взять размеры из карточки",delegate{astmFields["dn"].Text=fields["dn"].Text;astmFields["id"].Text=fields["inner"].Text;astmFields["length"].Text=fields["length"].Text;astmFields["wall"].Text=fields["wall"].Text;astmFields["force5"].Clear();astmFields["force10"].Clear();astmResult.Text="Размеры перенесены. Нажмите Рассчитать."; }));
      buttons.Controls.Add(Button("Рассчитать",delegate{Try(delegate{CalculateAstm(false);});}));
      buttons.Controls.Add(Button("Внести PS в карточку",delegate{Try(delegate{CalculateAstm(true);});}));
      TableLayoutPanel table=new TableLayoutPanel();table.ColumnCount=2;table.AutoSize=true;table.Dock=DockStyle.Top;table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
      string[] names={"dn","id","length","wall","force5","force10"};
      string[] captions={"Номинальный диаметр DN, мм","Средний внутренний диаметр d, мм","Средняя длина кольца L, мм","Средняя толщина стенки, мм","Измеренная сила при 5% прогиба, кН","Измеренная сила при 10% прогиба, кН"};
      for(int i=0;i<names.Length;i++){Panel cell=new Panel();cell.Height=58;cell.Dock=DockStyle.Fill;cell.Margin=new Padding(4);Label l=new Label();l.Text=captions[i];l.Dock=DockStyle.Top;l.Height=22;TextBox t=new TextBox();t.Dock=DockStyle.Top;astmFields.Add(names[i],t);t.TextChanged+=delegate{if(astmResult!=null)astmResult.Text="Входные данные изменились. Нажмите Рассчитать.";};cell.Controls.Add(t);cell.Controls.Add(l);table.Controls.Add(cell,i%2,i/2);}
      astmResult=new Label();astmResult.Dock=DockStyle.Top;astmResult.Height=250;astmResult.Padding=new Padding(6);astmResult.Font=new Font(Font.FontFamily,11);astmResult.ForeColor=navy;astmResult.Text="Введите размеры; нагрузку можно добавить позже.";
      Label note=new Label();note.Dock=DockStyle.Top;note.Height=98;note.ForeColor=teal;note.Text="PS = (полная сила / длина образца) / изменение внутреннего диаметра. В расчёте кН и мм переводятся в кПа. PS не является классом SN. Проверка длины использует исходные дюймовые размеры стандарта; для DN800 12,0 in (в тексте 300 мм). Результаты не подтверждают полное соответствие ASTM: поверка, кондиционирование, оснастка и фактическая методика проверяются отдельно.";
      scroll.Controls.Add(note);scroll.Controls.Add(astmResult);scroll.Controls.Add(buttons);scroll.Controls.Add(table);scroll.Controls.Add(heading);page.Controls.Add(scroll);
    }
    double AstmNumber(string k,string label){
      double d;string txt=astmFields[k].Text.Trim().Replace(',','.');
      if(!double.TryParse(txt,NumberStyles.Float,CultureInfo.InvariantCulture,out d))throw new ArgumentException(label+": введите число.");
      Astm.RequirePositive(d,label);return d;
    }
    static string Metric(double value){return value.ToString("0.###",CultureInfo.GetCultureInfo("ru-RU"));}
    void CalculateAstm(bool record){
      double dn=AstmNumber("dn","DN"),id=AstmNumber("id","Внутренний диаметр"),len=AstmNumber("length","Длина");
      if(astmFields["wall"].Text.Trim().Length>0)AstmNumber("wall","Толщина стенки");
      double min=Astm.MinimumLength(dn),d5=Astm.Deflection(id,5),d10=Astm.Deflection(id,10);
      bool lengthOK=len>=min;
      string info="Контрольные прогибы: 5% = "+Metric(d5)+" мм; 10% = "+Metric(d10)+" мм.\r\nМинимальная длина (ASTM §7.2, дюймовая основа): "+Metric(min)+" мм; фактически "+Metric(len)+" мм.\r\n";
      info+=lengthOK?"Длина удовлетворяет §7.2. Остальные требования не проверены.":"ВНИМАНИЕ: недостаточная длина. Только справочный расчёт, не протокол по ASTM.";
      double f5=0,f10=0;bool has5=astmFields["force5"].Text.Trim().Length>0,has10=astmFields["force10"].Text.Trim().Length>0;
      if(has5)f5=AstmNumber("force5","Нагрузка при 5%");
      if(has10)f10=AstmNumber("force10","Нагрузка при 10%");
      string ps5=has5?Metric(Astm.PipeStiffness(f5,len,d5)):"нет измерения";
      string ps10=has10?Metric(Astm.PipeStiffness(f10,len,d10)):"нет измерения";
      info+="\r\n\r\nPS при 5%: "+ps5+(has5?" кПа":"")+"\r\nPS при 10%: "+ps10+(has10?" кПа":"")+"\r\nPS ≠ SN.";
      if(f5>100||f10>100)info+="\r\nВнимание: введённая сила превышает предел 100 кН, принятый в прототипе; сверить исходные данные.";
      astmResult.ForeColor=lengthOK?navy:Color.DarkRed;astmResult.Text=info;
      if(record){
        if(!lengthOK||!has5||!has10||f5>100||f10>100)throw new InvalidOperationException("Для переноса результата требуются соответствующая длина, обе фактические силы и проверка диапазона нагрузки.");
        if(MessageBox.Show("Перенести исходные размеры и расчёт PS в текущую карточку? Результат требует проверки лабораторией.","Перенос результата",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
        foreach(string k in new string[]{"dn","length","wall"})fields[k].Text=astmFields[k].Text;fields["inner"].Text=astmFields["id"].Text;fields["method"].Text="ASTM D2412-21";fields["stiffness"].Text="PS5="+ps5+"; PS10="+ps10;fields["unit"].Text="кПа";fields["requirement"].Text="Требуется проверка всех условий ASTM; PS не SN.";status.Text="  Расчёт перенесён в карточку.";
      }
    }
    void ShowSeries(Series s,string source){current=s;currentSource=source;plot.Data=s;stats.Text=source+"  ·  "+s.Id+"\r\n"+s.Time.Length+" точек   |   Макс. "+s.Peak.ToString("0.###")+" кН   |   "+s.Duration.ToString("0.###")+" с";slider.Maximum=s.Time.Length-1;slider.Value=slider.Maximum;UpdatePoint();}
    void UpdatePoint(){if(current==null)return;int j=slider.Value;plot.Point=j;plot.Invalidate();values.Text="Точка "+(j+1)+" / "+current.Time.Length+"     Время "+current.Time[j].ToString("0.###")+" с     Усилие "+current.Force[j].ToString("0.####")+" кН\r\nУдлинение "+(current.Extension==null?"—":current.Extension[j].ToString("0.####")+" мм")+"     Перемещение "+(current.Displacement==null?"—":current.Displacement[j].ToString("0.####")+" мм");}
    void Try(Action a){try{a();}catch(Exception ex){MessageBox.Show(ex.Message,"PipeLab",MessageBoxButtons.OK,MessageBoxIcon.Warning);}}
    void Save(object sender,EventArgs e){using(SaveFileDialog d=new SaveFileDialog()){d.Filter="Карточка PipeLab|*.xml";d.FileName="PipeLab-card.xml";if(d.ShowDialog()!=DialogResult.OK)return;Try(delegate{XmlWriterSettings settings=new XmlWriterSettings();settings.Indent=true;using(XmlWriter w=XmlWriter.Create(d.FileName,settings)){w.WriteStartElement("pipelab");w.WriteAttributeString("version","1");foreach(string k in keys){w.WriteStartElement("field");w.WriteAttributeString("name",k);w.WriteString(fields[k].Text);w.WriteEndElement();}for(int row=0;row<measurements.Rows.Count;row++)for(int col=0;col<5;col++){w.WriteStartElement("measurement");w.WriteAttributeString("row",row.ToString());w.WriteAttributeString("col",col.ToString());w.WriteString(Convert.ToString(measurements.Rows[row].Cells[col].Value));w.WriteEndElement();}w.WriteEndElement();}status.Text="  Карточка сохранена.";});}}
    void Open(object sender,EventArgs e){using(OpenFileDialog d=new OpenFileDialog()){d.Filter="Карточки|*.xml;*.json|Все файлы|*.*";if(d.ShowDialog()!=DialogResult.OK)return;Try(delegate{if(new FileInfo(d.FileName).Length>1024*1024)throw new InvalidDataException("Карточка слишком большая.");Dictionary<string,string> next=new Dictionary<string,string>();string[,] cells=new string[5,5];
      if(Path.GetExtension(d.FileName).Equals(".json",StringComparison.OrdinalIgnoreCase)){JavaScriptSerializer j=new JavaScriptSerializer();Dictionary<string,object> root=j.Deserialize<Dictionary<string,object>>(File.ReadAllText(d.FileName));if(!root.ContainsKey("format")||Convert.ToString(root["format"])!="pipelab-1")throw new InvalidDataException("Неизвестный формат JSON.");Dictionary<string,object> values=(Dictionary<string,object>)root["fields"];foreach(string k in keys)if(values.ContainsKey(k))next[k]=Convert.ToString(values[k]);string[] prefixes={"time","load","deflection","strain","comment"};for(int row=0;row<5;row++)for(int col=0;col<5;col++){string k=prefixes[col]+(row+1);if(values.ContainsKey(k))cells[row,col]=Convert.ToString(values[k]);}}
      else{XmlDocument doc=new XmlDocument();doc.XmlResolver=null;XmlReaderSettings rs=new XmlReaderSettings();rs.ProhibitDtd=true;using(XmlReader rd=XmlReader.Create(d.FileName,rs))doc.Load(rd);if(doc.DocumentElement.Name!="pipelab"||doc.DocumentElement.GetAttribute("version")!="1")throw new InvalidDataException("Неизвестный формат XML.");foreach(XmlElement f in doc.SelectNodes("/pipelab/field"))next[f.GetAttribute("name")]=f.InnerText;foreach(XmlElement f in doc.SelectNodes("/pipelab/measurement")){int r,c;if(int.TryParse(f.GetAttribute("row"),out r)&&int.TryParse(f.GetAttribute("col"),out c)&&r>=0&&r<5&&c>=0&&c<5)cells[r,c]=f.InnerText;}}
      foreach(string k in keys)fields[k].Text=next.ContainsKey(k)?next[k]:"";for(int row=0;row<5;row++)for(int col=0;col<5;col++)measurements.Rows[row].Cells[col].Value=cells[row,col];status.Text="  Карточка открыта.";});}}
    void Print(object sender,EventArgs e){Try(delegate{using(PrintDocument p=new PrintDocument()){p.DocumentName="PipeLab · рабочий лист";p.DefaultPageSettings.Margins=new Margins(45,45,45,45);p.PrintPage+=PrintPage;using(PrintPreviewDialog d=new PrintPreviewDialog()){d.Document=p;d.Width=900;d.Height=700;d.ShowDialog();}}});}
    void PrintPage(object sender,PrintPageEventArgs e){Graphics g=e.Graphics;Rectangle b=e.MarginBounds;float y=b.Top;using(Font title=new Font("Segoe UI",16,FontStyle.Bold))using(Font normal=new Font("Segoe UI",10))using(Font small=new Font("Segoe UI",9)){g.DrawString("PipeLab — кольцевая жёсткость",title,Brushes.Black,b.Left,y);y+=32;g.DrawString("Рабочий лист · ручной ввод · черновик",normal,Brushes.DimGray,b.Left,y);y+=30;for(int i=0;i<keys.Length;i++){float half=b.Width/2f;RectangleF area=new RectangleF(b.Left+(i%2)*half,y,half-8,42);g.DrawString(labels[i]+": "+fields[keys[i]].Text,normal,Brushes.Black,area);if(i%2==1||i==keys.Length-1)y+=44;}
      y+=12;float cw=b.Width/5f;for(int c=0;c<5;c++)g.DrawString(measurements.Columns[c].HeaderText,small,Brushes.Black,new RectangleF(b.Left+c*cw,y,cw,30));y+=26;
      for(int r=0;r<5;r++){for(int c=0;c<5;c++){RectangleF cell=new RectangleF(b.Left+c*cw,y,cw,34);g.DrawRectangle(Pens.Gray,cell.X,cell.Y,cell.Width,cell.Height);g.DrawString(Convert.ToString(measurements.Rows[r].Cells[c].Value),small,Brushes.Black,cell);}y+=34;}
      g.DrawString("Результат и заключение: заполняются после проверки методики.",normal,Brushes.Black,b.Left,y+16);}e.HasMorePages=false;}
  }
  static class Program {
    [STAThread] static int Main(string[] args){
      if(args.Length>0&&args[0]=="--self-test"){try{
        string folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"examples");
        Series s=Series.Load(Path.Combine(folder,"SYNTHETIC.LT"));
        if(s.Time.Length!=5||Math.Abs(s.Peak-4)>1e-8||Math.Abs(s.Duration-4)>1e-8||Math.Abs(s.Displacement[4]+40)>1e-8)throw new Exception("Synthetic curve failed.");
        ReplaySession replay=new ReplaySession(s);replay.Advance(2);if(replay.Count!=3||replay.Complete)throw new Exception("Replay progression failed.");replay.Advance(4);if(!replay.Complete||replay.Count!=5)throw new Exception("Replay end failed.");
        if(Math.Abs(Astm.Deflection(800,5)-40)>1e-8||Math.Abs(Astm.PipeStiffness(3.2,320,40)-250)>1e-8)throw new Exception("PS calculation failed.");
        if(ArchivePath.RelativeCurve("20990000000001")!=Path.Combine("2099","0000000001.LT")||ArchivePath.RelevantTable("Debug"))throw new Exception("Archive path failed.");
        string sample=Path.Combine(folder,"SYNTHETIC.txt");
        TxtArchive t=TxtArchive.Read(sample);if(t.Curve.Time.Length!=5||t.Curve.Peak!=4)throw new Exception("TXT parse failed.");
        WizardReview.SelfTest(sample);SavedImportsTest.Run(sample);ProtocolArchive.SelfTest(sample);OfflineR4Tests.Run();
        File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"SELFTEST.txt"),"PASS: synthetic curve, replay, PS, archive mapping, workflow review, TXT auto-import, protocol archive, hash verification, Excel XML export, experimental offline R4 synthetic math. No hardware queried.",Encoding.UTF8);return 0;
      }catch(Exception ex){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"SELFTEST.txt"),"FAIL: "+ex.Message,Encoding.UTF8);return 1;}}
      Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);Application.Run(new MainForm());return 0;
    }
  }
}
