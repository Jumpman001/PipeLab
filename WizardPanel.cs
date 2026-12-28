using System;
using System.IO;
using System.Text;
using System.Globalization;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using System.Security.Cryptography;
namespace PipeLab {
  // Pure review of saved measurements. No device handles, commands, or motion.
  sealed class WizardInput {
    public string Sample, Operator, Batch, Method, Ref, SourcePath, SourceHash, SourceSample, SourceDate, MeasureNote;
    public double DN, ID, Wall, Length, Temperature, Force5, MinPS;
    public bool Verified, Match, ActualDeflection, ApprovedCriterion;
  }
  sealed class WizardResult {
    public bool HasPS, CanCompare, Meets;
    public double Deflection, PS;
    public readonly List<string> Issues=new List<string>();
    public string Decision { get { return !CanCompare?"ЗАКЛЮЧЕНИЕ НЕ СФОРМИРОВАНО":Meets?"PS СООТВЕТСТВУЕТ ВВЕДЁННОМУ ТРЕБОВАНИЮ":"PS НЕ СООТВЕТСТВУЕТ ВВЕДЁННОМУ ТРЕБОВАНИЮ"; } }
  }
  static class WizardReview {
    public static WizardResult Evaluate(WizardInput a) {
      WizardResult r=new WizardResult();
      if(a.Method!="ASTM D2412-21") {r.Issues.Add("Метод пока не реализован. Не подменять ISO класс SN расчётом ASTM PS.");return r;}
      Astm.RequirePositive(a.DN,"DN");Astm.RequirePositive(a.ID,"Внутренний диаметр");Astm.RequirePositive(a.Wall,"Толщина стенки");Astm.RequirePositive(a.Length,"Длина");
      if(double.IsNaN(a.Temperature)||double.IsInfinity(a.Temperature)||a.Temperature<0||a.Temperature>100)throw new ArgumentException("Сверьте температуру испытания.");
      r.Deflection=Astm.Deflection(a.ID,5);
      if(a.Length<Astm.MinimumLength(a.DN))r.Issues.Add("Длина ниже минимальной по действующему расчёту §7.2 (дюймовая основа). Только справочный расчёт.");
      if(String.IsNullOrEmpty(a.Sample)||String.IsNullOrEmpty(a.Operator)||String.IsNullOrEmpty(a.Batch))r.Issues.Add("Нужны номер образца, партия и оператор.");
      if(!a.Verified)r.Issues.Add("Не подтверждены поверка, оснастка, кондиционирование и утверждённая процедура.");
      if(!a.Match||String.IsNullOrEmpty(a.SourceHash))r.Issues.Add("Нет подтверждённого исходного TXT или его идентификаторы не совпадают с карточкой.");
      if(!a.ActualDeflection||String.IsNullOrEmpty(a.MeasureNote))r.Issues.Add("Нет подтверждения реального изменения внутреннего диаметра. Ход траверсы не принимается автоматически за прогиб.");
      if(a.Force5<=0||a.Force5>100||double.IsNaN(a.Force5)||double.IsInfinity(a.Force5))r.Issues.Add("Нет достоверной нагрузки при фактическом 5%-ном прогибе в диапазоне аппарата.");
      else if(a.ActualDeflection&&!String.IsNullOrEmpty(a.MeasureNote)){r.HasPS=true;r.PS=Astm.PipeStiffness(a.Force5,a.Length,r.Deflection);}
      if(a.MinPS<=0||double.IsNaN(a.MinPS)||double.IsInfinity(a.MinPS)||String.IsNullOrEmpty(a.Ref)||!a.ApprovedCriterion)r.Issues.Add("Нет утверждённого требования PS при 5% (кПа) и ссылки на документ. SN не является PS.");
      r.CanCompare=r.HasPS&&r.Issues.Count==0;r.Meets=r.CanCompare&&r.PS>=a.MinPS;return r;
    }
    public static string Hash(string file){using(SHA256 s=SHA256.Create())using(FileStream fs=File.OpenRead(file)){byte[] h=s.ComputeHash(fs);return BitConverter.ToString(h).Replace("-","").ToLowerInvariant();}}
    public static bool Matches(TxtArchive t,WizardInput a) {
      double dn,id,l,w;
      return t.Get("SampleID").Equals(a.Sample,StringComparison.OrdinalIgnoreCase)&&
        double.TryParse(t.Get("Nominal diameter(mm)"),NumberStyles.Float,CultureInfo.InvariantCulture,out dn)&&
        double.TryParse(t.Get("internaldiameter(mm)"),NumberStyles.Float,CultureInfo.InvariantCulture,out id)&&
        double.TryParse(t.Get("L(mm)"),NumberStyles.Float,CultureInfo.InvariantCulture,out l)&&
        double.TryParse(t.Get("H(mm)"),NumberStyles.Float,CultureInfo.InvariantCulture,out w)&&
        Math.Abs(dn-a.DN)<0.01&&Math.Abs(id-a.ID)<0.01&&Math.Abs(l-a.Length)<0.01&&Math.Abs(w-a.Wall)<0.01;
    }
    public static void SelfTest(string actual) {
      TxtArchive t=TxtArchive.Read(actual);
      WizardInput a=new WizardInput();a.Method="ASTM D2412-21";a.Sample="SYNTHETIC-DEMO";a.Operator="Test";a.Batch="A";a.DN=400;a.ID=402;a.Length=300;a.Wall=5;a.Temperature=10;a.SourceHash=Hash(actual);a.Match=Matches(t,a);a.Force5=2.2;a.MinPS=200;a.Verified=true;a.ApprovedCriterion=true;a.Ref="test";
      WizardResult r=Evaluate(a);if(!a.Match||r.CanCompare||r.HasPS||r.Issues.Count<2)throw new Exception("Wizard accepted unverified synthetic test.");
      a.DN=800;a.ID=800;a.Length=320;a.Force5=3.2;a.ActualDeflection=true;a.MeasureNote="Test evidence";a.Match=true;r=Evaluate(a);
      if(!r.CanCompare||!r.Meets||Math.Abs(r.PS-250)>0.0001)throw new Exception("Wizard valid comparison test failed.");
      a.MinPS=300;r=Evaluate(a);if(!r.CanCompare||r.Meets)throw new Exception("Wizard nonconformity test failed.");
      a.ApprovedCriterion=false;if(Evaluate(a).CanCompare)throw new Exception("Wizard accepted unapproved limits.");
      a.Method="ISO 7685 (подготовка)";if(Evaluate(a).CanCompare)throw new Exception("Wizard substituted ASTM for ISO.");
    }
  }
  sealed class WizardPanel : UserControl {
    readonly TabControl steps=new TabControl();readonly Dictionary<string,TextBox> f=new Dictionary<string,TextBox>();
    readonly ComboBox method=new ComboBox();readonly CheckBox verified=new CheckBox(),actual=new CheckBox(),approved=new CheckBox(),linked=new CheckBox();
    readonly Label source=new Label(),precheck=new Label(),outcome=new Label();readonly TextBox report=new TextBox();
    TxtArchive archive;string path="",hash="";
    static readonly Color Navy=Color.FromArgb(17,47,69), Teal=Color.FromArgb(0,107,99);
    public WizardPanel():this(new ProtocolArchive(Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PipeLab"),"Protocols")),delegate{}){}
    public WizardPanel(ProtocolArchive store,Action saved){
      Dock=DockStyle.Fill;BackColor=Color.White;Font=new Font("Segoe UI",10);
      Label top=Label("МАСТЕР ИСПЫТАНИЙ  |  1 · Метод   2 · Образец   3 · Результат   4 · Протокол",48,true);top.Dock=DockStyle.Top;top.BackColor=Navy;top.ForeColor=Color.White;top.Padding=new Padding(12);
      Label warning=Label("Автономный режим: обработка сохранённых результатов. Управление приводом отключено. Для испытаний используется действующая утверждённая процедура лаборатории и MaxTest.",52,false);warning.Dock=DockStyle.Top;warning.ForeColor=Color.DarkRed;warning.Padding=new Padding(12,5,12,0);
      steps.Dock=DockStyle.Fill; Controls.Add(steps);Controls.Add(warning);Controls.Add(top);
      FlowLayoutPanel s1=Page("1. Метод");
      s1.Controls.Add(Label("Выберите метод испытания",34,true));
      method.DropDownStyle=ComboBoxStyle.DropDownList;method.Width=650;method.Items.AddRange(new object[]{"ASTM D2412-21","ISO 7685 (подготовка)","Растяжение (подготовка)"});method.SelectedIndex=0;s1.Controls.Add(method);
      s1.Controls.Add(Label("ASTM: PS при 5% прогиба, кПа. Это не класс SN. ISO и растяжение будут добавлены после утверждения методики, оснастки, калибровки и критериев.",70,false));
      s1.Controls.Add(Btn("Далее →",delegate{if(method.SelectedIndex!=0){MessageBox.Show("Выбранный метод пока не квалифицирован. Нет расчёта или заключения по этому методу.");return;}steps.SelectedIndex=1;}));
      FlowLayoutPanel s2=Page("2. Образец");s2.Controls.Add(Label("Данные фактически измеренного образца",34,true));
      Group(s2,"sample","Идентификатор образца","");Group(s2,"batch","Партия / заказ","");Group(s2,"operator","ФИО оператора","");
      Group(s2,"dn","DN, мм","");Group(s2,"id","Средний внутренний диаметр, мм","");Group(s2,"wall","Средняя толщина стенки, мм","");Group(s2,"length","Средняя длина кольца, мм","");Group(s2,"temp","Температура испытания, °C","");
      verified.Text="Подтверждены поверка, оснастка, кондиционирование и утверждённая процедура";verified.Width=680;verified.Height=45;s2.Controls.Add(verified);
      precheck.Width=680;precheck.Height=68;precheck.ForeColor=Teal;s2.Controls.Add(precheck);
      s2.Controls.Add(Btn("Проверить размеры",delegate{Try(delegate{WizardInput a=Input(false);double min=Astm.MinimumLength(a.DN);precheck.Text="Контрольный прогиб 5%: "+Fmt(Astm.Deflection(a.ID,5))+" мм. Минимальная длина: "+Fmt(min)+" мм. "+(a.Length>=min?"Длина удовлетворяет расчёту §7.2.":"Длина недостаточна — только справочно.");});}));
      s2.Controls.Add(Btn("Далее →",delegate{steps.SelectedIndex=2;}));
      FlowLayoutPanel s3=Page("3. Результат");s3.Controls.Add(Label("Сохранённый экспорт MaxTest",34,true));
      s3.Controls.Add(Label("Выполните испытание по утверждённой процедуре лаборатории в MaxTest. Здесь программа не посылает команд движения. После испытания сохраните TXT и импортируйте его.",64,false));
      s3.Controls.Add(Btn("Открыть TXT MaxTest",delegate{Try(LoadTxt);}));
      source.Width=680;source.Height=110;source.ForeColor=Teal;source.Text="Запись ещё не выбрана.";s3.Controls.Add(source);linked.Text="Подтверждаю, что этот экспорт относится к данной партии и образцу";linked.Width=680;linked.Height=44;s3.Controls.Add(linked);
      s3.Controls.Add(Label("Введите фактически измеренную силу при 5%-ном изменении внутреннего диаметра. Не используйте автоматически ход траверсы, максимум нагрузки или заданный класс SN.",58,false));
      Group(s3,"force","Подтверждённая сила при 5%, кН","");Group(s3,"measure","Источник фактического прогиба и силы (запись/прибор)","");
      actual.Text="Измерение силы и фактического прогиба подтверждено ответственным специалистом";actual.Width=680;actual.Height=45;s3.Controls.Add(actual);
      Group(s3,"min","Требуемый минимум PS при 5%, кПа (не SN)","");Group(s3,"ref","Документ/пункт, утверждающий критерий","");
      approved.Text="Утверждён именно этот критерий PS при 5%, не конвертация класса SN";approved.Width=680;approved.Height=45;s3.Controls.Add(approved);
      s3.Controls.Add(Btn("Рассчитать / протокол →",delegate{Try(Calculate);}));
      FlowLayoutPanel s4=Page("4. Протокол");outcome.Width=680;outcome.Height=60;outcome.Font=new Font(Font.FontFamily,12,FontStyle.Bold);s4.Controls.Add(outcome);
      report.Multiline=true;report.ReadOnly=true;report.Width=690;report.Height=330;report.ScrollBars=ScrollBars.Vertical;s4.Controls.Add(report);
      s4.Controls.Add(Btn("Пересчитать",delegate{Try(Calculate);}));
      s4.Controls.Add(Btn("Сохранить в журнал ОТК",delegate{Try(delegate{Calculate();WizardInput a=Input(true);ProtocolRecord r=store.Save(a,WizardReview.Evaluate(a),report.Text);MessageBox.Show("Протокол и копия исходного TXT сохранены в журнале.\r\nID: "+r.Id.Substring(0,12),"Журнал ОТК");saved();});}));
      s4.Controls.Add(Btn("Экспорт рабочего протокола TXT",delegate{Try(delegate{Calculate();using(SaveFileDialog d=new SaveFileDialog()){d.Filter="Текстовый протокол|*.txt";d.FileName="PipeLab-protocol.txt";if(d.ShowDialog()==DialogResult.OK)File.WriteAllText(d.FileName,report.Text,new UTF8Encoding(true));}});}));
      s4.Controls.Add(Btn("Новый образец",delegate{if(MessageBox.Show("Начать новую карточку?","Новая карточка",MessageBoxButtons.YesNo)==DialogResult.Yes){foreach(TextBox b in f.Values)b.Clear();archive=null;path=hash="";source.Text="Запись ещё не выбрана.";verified.Checked=actual.Checked=approved.Checked=linked.Checked=false;precheck.Text=report.Text=outcome.Text="";steps.SelectedIndex=0;}}));
    }
    FlowLayoutPanel Page(string title){TabPage p=new TabPage(title);steps.TabPages.Add(p);FlowLayoutPanel x=new FlowLayoutPanel();x.Dock=DockStyle.Fill;x.FlowDirection=FlowDirection.TopDown;x.WrapContents=false;x.AutoScroll=true;x.Padding=new Padding(16);p.Controls.Add(x);return x;}
    Label Label(string text,int height,bool bold){Label l=new Label();l.Width=680;l.Height=height;l.Text=text;l.ForeColor=Navy;if(bold)l.Font=new Font(Font.FontFamily,12,FontStyle.Bold);return l;}
    Button Btn(string label,EventHandler a){Button b=new Button();b.Text=label;b.Height=38;b.Width=330;b.Click+=a;return b;}
    void Group(FlowLayoutPanel p,string k,string caption,string initial){Panel g=new Panel();g.Width=680;g.Height=51;Label l=new Label();l.Text=caption;l.Dock=DockStyle.Top;l.Height=21;TextBox t=new TextBox();t.Text=initial;t.Dock=DockStyle.Top;f.Add(k,t);g.Controls.Add(t);g.Controls.Add(l);p.Controls.Add(g);}
    void Try(Action a){try{a();}catch(Exception e){MessageBox.Show(e.Message,"Проверка данных",MessageBoxButtons.OK,MessageBoxIcon.Warning);}}
    static string Fmt(double d){return d.ToString("0.###",CultureInfo.GetCultureInfo("ru-RU"));}
    double Num(string k,bool blank){string v=f[k].Text.Trim().Replace(',','.');if(blank&&v.Length==0)return 0;double d;if(!double.TryParse(v,NumberStyles.Float,CultureInfo.InvariantCulture,out d)||Double.IsNaN(d)||Double.IsInfinity(d))throw new ArgumentException("Проверьте поле: "+k);return d;}
    WizardInput Input(bool result){WizardInput a=new WizardInput();a.Sample=f["sample"].Text.Trim();a.Batch=f["batch"].Text.Trim();a.Operator=f["operator"].Text.Trim();a.Method=method.Text;a.DN=Num("dn",false);a.ID=Num("id",false);a.Wall=Num("wall",false);a.Length=Num("length",false);a.Temperature=Num("temp",false);a.Verified=verified.Checked;a.ActualDeflection=actual.Checked;a.ApprovedCriterion=approved.Checked;a.Ref=f["ref"].Text.Trim();a.SourceHash=hash;a.SourcePath=path;a.MeasureNote=f["measure"].Text.Trim();a.Match=linked.Checked&&archive!=null&&WizardReview.Matches(archive,a);if(archive!=null){a.SourceSample=archive.Get("SampleID");a.SourceDate=archive.Get("TestDate");}a.Force5=result?Num("force",true):0;a.MinPS=result?Num("min",true):0;return a;}
    void LoadTxt(){using(OpenFileDialog d=new OpenFileDialog()){d.Filter="Экспорт MaxTest|*.txt";if(d.ShowDialog()!=DialogResult.OK)return;string before=WizardReview.Hash(d.FileName);TxtArchive t=TxtArchive.Read(d.FileName);string h=WizardReview.Hash(d.FileName);if(before!=h)throw new InvalidDataException("TXT изменился при чтении. Выберите завершённый экспорт заново.");archive=t;path=d.FileName;hash=h;Dictionary<string,string> m=new Dictionary<string,string>{{"sample","SampleID"},{"operator","Operator"},{"dn","Nominal diameter(mm)"},{"id","internaldiameter(mm)"},{"wall","H(mm)"},{"length","L(mm)"}};foreach(KeyValuePair<string,string> kv in m)if(f[kv.Key].Text.Trim().Length==0)f[kv.Key].Text=t.Get(kv.Value);foreach(KeyValuePair<string,string> kv in t.Header)if(kv.Key.StartsWith("test temperature",StringComparison.OrdinalIgnoreCase)&&f["temp"].Text.Trim().Length==0)f["temp"].Text=kv.Value;actual.Checked=linked.Checked=false;f["force"].Clear();f["measure"].Clear();source.Text=t.Label()+"\r\n"+t.Curve.Time.Length+" точек; макс. "+Fmt(t.Curve.Peak)+" кН; "+Fmt(t.Curve.Duration)+" с.\r\nПроверьте идентификаторы и измерения. Максимум не используется автоматически.";} }
    void Calculate(){if(archive!=null&&WizardReview.Hash(path)!=hash)throw new InvalidDataException("TXT изменился после выбора. Откройте завершённую запись заново.");WizardInput a=Input(true);WizardResult r=WizardReview.Evaluate(a);outcome.Text=r.Decision;outcome.ForeColor=r.CanCompare?(r.Meets?Teal:Color.DarkRed):Color.DarkRed;StringBuilder b=new StringBuilder();b.AppendLine("PipeLab 1.9 — РАБОЧИЙ ПРОТОКОЛ / НЕ СЕРТИФИКАТ");b.AppendLine(r.Decision);b.AppendLine("Метод: "+a.Method);b.AppendLine("Образец: "+a.Sample+" | Партия: "+a.Batch+" | Оператор: "+a.Operator);b.AppendLine("Дата записи: "+a.SourceDate+" | Дата расчёта: "+DateTime.Now.ToString("dd.MM.yyyy HH:mm"));b.AppendLine("DN "+Fmt(a.DN)+"; d "+Fmt(a.ID)+" мм; L "+Fmt(a.Length)+" мм; стенка "+Fmt(a.Wall)+" мм; t "+Fmt(a.Temperature)+" °C");if(r.Deflection>0)b.AppendLine("5% прогиб: "+Fmt(r.Deflection)+" мм; нагрузка: "+(a.Force5>0?Fmt(a.Force5)+" кН":"не введена"));b.AppendLine("PS при 5%: "+(r.HasPS?Fmt(r.PS)+" кПа":"не рассчитано"));b.AppendLine("Введённый критерий: "+(a.MinPS>0?Fmt(a.MinPS)+" кПа":"нет")+"; документ: "+a.Ref);b.AppendLine("Подтверждение измерения: "+a.MeasureNote);b.AppendLine("Источник: "+Path.GetFileName(a.SourcePath)+" | SHA-256 "+a.SourceHash);b.AppendLine("PS ≠ SN. Сравнение только отдельного показателя одного образца. Для решения о партии необходимы все требования стандарта, программы испытаний и подтверждение лабораторией.");foreach(string x in r.Issues)b.AppendLine("• "+x);report.Text=b.ToString();steps.SelectedIndex=3;}
  }
}
