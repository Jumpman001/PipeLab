using System;
using System.IO;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows.Forms;
namespace PipeLab {
  sealed class SavedImportsPanel : UserControl {
    readonly Label folderLabel=new Label(), message=new Label();
    readonly ListBox list=new ListBox();
    readonly Button choose=new Button(), stop=new Button(), view=new Button();
    readonly Timer timer=new Timer();
    readonly Action<TxtArchive> display;
    SavedImports store;
    string folder="", lastLog="Ожидаю стабильные TXT.";
    bool running=false,busy=false;
    string[] paths=new string[0];
    public SavedImportsPanel(Action<TxtArchive> display){
      this.display=display;Dock=DockStyle.Fill;Padding=new Padding(12);
      Label title=new Label();title.Dock=DockStyle.Top;title.Height=68;
      title.Text="Автоимпорт экспортов TXT · только чтение сохранённых файлов\r\nВыберите отдельную папку, куда вручную сохраняете TXT из MaxTest. Не выбирайте папку программы MaxTest.\r\nКопии сохраняются в локальном архиве. Не подтверждает завершение испытания или соответствие стандарту.";
      FlowLayoutPanel buttons=new FlowLayoutPanel();buttons.Dock=DockStyle.Top;buttons.Height=42;
      choose.Text="Выбрать папку / начать";choose.AutoSize=true;choose.Click+=Choose;
      stop.Text="Пауза";stop.AutoSize=true;stop.Enabled=false;stop.Click+=delegate{running=false;timer.Stop();stop.Enabled=false;choose.Enabled=!busy;message.Text="Автоимпорт приостановлен." ;};
      view.Text="Открыть график";view.AutoSize=true;view.Click+=Open;
      buttons.Controls.Add(choose);buttons.Controls.Add(stop);buttons.Controls.Add(view);
      folderLabel.Dock=DockStyle.Top;folderLabel.Height=28;folderLabel.Text="Папка экспорта не выбрана.";
      message.Dock=DockStyle.Bottom;message.Height=75;message.Text="Выберите папку. Исходные файлы не изменяются.";
      list.Dock=DockStyle.Fill;list.HorizontalScrollbar=true;list.DoubleClick+=Open;
      Controls.Add(list);Controls.Add(message);Controls.Add(folderLabel);Controls.Add(buttons);Controls.Add(title);
      timer.Interval=6000;timer.Tick+=delegate{Scan();};
      try{store=new SavedImports(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PipeLab\\SavedTxt"));RefreshList();}
      catch(Exception e){message.Text="Не удалось открыть локальный архив: "+e.Message;choose.Enabled=false;view.Enabled=false;}
    }
    void Choose(object sender,EventArgs e){
      if(busy||store==null)return;
      using(FolderBrowserDialog d=new FolderBrowserDialog()){
        d.Description="Отдельная папка экспортов TXT из MaxTest";d.ShowNewFolderButton=false;
        if(Directory.Exists(folder))d.SelectedPath=folder;
        if(d.ShowDialog()!=DialogResult.OK)return;
        folder=d.SelectedPath;folderLabel.Text=folder;store.Reset();lastLog="Ожидаю стабильные TXT.";running=true;
        choose.Enabled=false;stop.Enabled=true;timer.Start();Scan();
      }
    }
    void Scan(){
      if(!running||busy||store==null)return;
      busy=true;
      string selected=folder;
      BackgroundWorker worker=new BackgroundWorker();
      worker.DoWork+=delegate(object sender,DoWorkEventArgs e){
        List<string> log=new List<string>();
        int added=store.Scan(selected,DateTime.UtcNow,log);
        e.Result=new object[]{added,log.ToArray()};
      };
      worker.RunWorkerCompleted+=delegate(object sender,RunWorkerCompletedEventArgs e){
        busy=false;worker.Dispose();if(IsDisposed)return;
        if(e.Error!=null){running=false;timer.Stop();stop.Enabled=false;choose.Enabled=true;message.Text=e.Error.Message;return;}
        try{
          object[] res=(object[])e.Result;int n=(int)res[0];string[] log=(string[])res[1];
          if(n>0)RefreshList();
          if(log.Length>0)lastLog=log[log.Length-1];
          if(running)message.Text="В архиве: "+paths.Length+". "+(n>0?"Новых: "+n+". ":"")+"\r\n"+lastLog+" Проверка каждые 6 секунд.";
        }catch(Exception ex){message.Text=ex.Message;}
        choose.Enabled=!running;
      };
      worker.RunWorkerAsync();
    }
    void RefreshList(){
      string old=list.SelectedIndex>=0&&list.SelectedIndex<paths.Length?paths[list.SelectedIndex]:null;
      paths=store.List();list.Items.Clear();
      foreach(string p in paths)list.Items.Add(Path.GetFileName(p)+"  ["+Path.GetFileName(Path.GetDirectoryName(p)).Substring(0,12)+"]");
      if(old!=null){int at=Array.IndexOf(paths,old);if(at>=0)list.SelectedIndex=at;}
      if(list.SelectedIndex<0&&list.Items.Count>0)list.SelectedIndex=list.Items.Count-1;
    }
    void Open(object sender,EventArgs e){
      if(list.SelectedIndex<0||list.SelectedIndex>=paths.Length)return;
      try{display(TxtArchive.Read(paths[list.SelectedIndex]));}
      catch(Exception ex){message.Text=ex.Message;}
    }
    protected override void Dispose(bool disposing){if(disposing){running=false;timer.Stop();timer.Dispose();}base.Dispose(disposing);}
  }
}
