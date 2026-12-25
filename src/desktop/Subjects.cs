using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

public class Subject {
    public string Name {get;set;}
    public Dictionary<string,string> Links {get;set;}
}

public class Progress {
    public Subject Subject {get;private set;}
    public string Name {get{return Subject.Name;}}
    public bool Unassigned {get;set;}
    public string Action {get{return Unassigned?"分科":"编辑";}}
    public Course[] Courses {get;private set;}
    public string Count {get{return Courses.Length+" 门课程";}}
    public string CourseName {get;private set;}
    public string Lesson {get;private set;}
    public string Finished {get;private set;}
    public string Remaining {get;private set;}
    public string Current {get;private set;}
    public Episode ResumeEpisode {get;private set;}
    public double Ratio {get;private set;}
    public string Percent {get{return Format(Ratio);}}
    public static double Fraction(long duration,long seconds){
        return duration<=0?0:Math.Max(0,Math.Min(1,(double)(duration-seconds)/duration));
    }
    public static string Format(double value){
        if(value>0 && value<.001)return "<0.1%";
        return (Math.Floor(value*1000)/10).ToString("0.#")+"%";
    }
    public Progress(Subject subject,Course[] all){
        Subject=subject;
        Courses=all.Where(c=>c.active && subject.Links.ContainsKey(c.id))
            .Select(c=>c.Named(subject.Links[c.id])).OrderByDescending(c=>c.at).ToArray();
        var last=Courses.FirstOrDefault();
        CourseName=last==null?"编辑科目以绑定课程":last.title;
        Lesson=last==null?"暂无在跟踪的课程":last.detail;
        long seconds=Courses.Sum(c=>c.seconds);
        Ratio=Fraction(Courses.Sum(c=>c.duration),seconds);
        int total=Courses.Sum(c=>c.total);
        int done=Courses.Sum(c=>c.done);
        Finished=done+" / "+total+" 集";
        Remaining="剩 "+(total-done)+" 集    约 "+Math.Ceiling(seconds/60.0)+" 分钟";
        Current="暂无播放进度";
        if(last!=null && last.rows!=null){
            int index=last.current;
            if(index==-1 && last.at==0)index=0;
            if(index>=0 && index<last.rows.Length)ResumeEpisode=last.rows[index];
        }
        if(last!=null && last.current>=0){
            int episode=last.current+1;
            double percent=0;
            if(ResumeEpisode!=null){
                string[] parts=(ResumeEpisode.time??"").Split('/');
                if(parts.Length==2){
                    double now=ToSeconds(parts[0]),length=ToSeconds(parts[1]);
                    if(length>0)percent=Math.Max(0,Math.Min(100,now/length*100));
                }
            }
            Current="第 "+episode+" 集 · "+Math.Floor(percent)+"%";
        }
    }
    static double ToSeconds(string value){
        string[] parts=value.Trim().Split(':');double total=0;
        foreach(string part in parts){double number;if(!double.TryParse(part,out number))return 0;total=total*60+number;}
        return total;
    }
}

public partial class Desktop {
    List<Subject> subjects=new List<Subject>();
    Subject selectedSubject,editingSubject;
    string subjectPath;
    readonly Dictionary<string,CheckBox> boxes=new Dictionary<string,CheckBox>();
    readonly Dictionary<string,TextBox> aliases=new Dictionary<string,TextBox>();

    void LoadSubjects(){
        subjectPath=Path.Combine(Root,"data","subjects-"+data.mid+".json");
        subjects=new List<Subject>();
        if(File.Exists(subjectPath))
            subjects=json.Deserialize<List<Subject>>(File.ReadAllText(subjectPath));
    }
    void SaveSubjects(List<Subject> changed){
        Directory.CreateDirectory(Path.GetDirectoryName(subjectPath));
        string temp=subjectPath+".tmp";
        File.WriteAllText(temp,json.Serialize(changed));
        if(File.Exists(subjectPath))File.Replace(temp,subjectPath,null);
        else File.Move(temp,subjectPath);
        subjects=changed;
    }
    void SetupSubjects(){
        Find<Button>("Home").Click+=delegate{Navigate("Home",null);};
        Find<Button>("Library").Click+=delegate{Navigate("Library",null);};
        Find<Button>("ReturnHome").Click+=delegate{Navigate("Home",null);};
        Find<Button>("NewSubject").Click+=delegate{Edit(null);};
        Find<Button>("StartSubject").Click+=async delegate{
            if(data.courses.Any(c=>c.active))Edit(null);
            else await Run(Manage);
        };
        Find<Button>("EditCurrent").Click+=delegate{Edit(selectedSubject);};
        Find<Button>("CancelSubject").Click+=delegate{Navigate("Home",null);};
        Find<Button>("SaveSubject").Click+=delegate{Commit(false);};
        Find<Button>("DeleteSubject").Click+=delegate{Commit(true);};
        Find<ItemsControl>("SubjectRows").AddHandler(Button.ClickEvent,new RoutedEventHandler(SubjectClick));
    }
    void SubjectClick(object sender,RoutedEventArgs e){
        var button=e.OriginalSource as Button;
        if(button==null)return;
        var row=button.DataContext as Progress;
        if(row==null)return;
        if(row.Unassigned)Edit(null,row.Courses[0].id);
        else if((string)button.Tag=="edit" || row.Courses.Length==0)Edit(row.Subject);
        else Navigate("Home",row.Subject);
    }
    void Navigate(string pageName,Subject subject){
        selectedSubject=subject;
        picking=pageName=="Manage";
        bool overview=pageName=="Home" && subject==null;
        Show("Overview",overview);Show("CoursePage",!overview);
        Show("SubjectHead",subject!=null);Show("Picker",picking);Show("Editor",false);
        Show("PhoneBand",subject==null && !picking);
        glassTabs.Select(pageName);
        Render(true);
    }
    Course[] UpdateOverview(){
        var rows=subjects.Select(s=>new Progress(s,data.courses)).ToList();
        var assigned=new HashSet<string>(subjects.SelectMany(s=>s.Links.Keys));
        foreach(var course in data.courses.Where(c=>c.active && !assigned.Contains(c.id))){
            var pending=new Subject{Name="待分科",Links=new Dictionary<string,string>{{course.id,""}}};
            rows.Add(new Progress(pending,new[]{course}){Unassigned=true});
        }
        Find<ItemsControl>("SubjectRows").ItemsSource=rows;
        Show("NoSubjects",rows.Count==0);
        Show("SubjectScroll",rows.Count>0);
        Show("NewSubject",rows.Count>0);
        int active=data.courses.Count(c=>c.active);
        Text("OverviewNote",subjects.Count+" 个科目    ·    按播放进度和时长估算，未知部分按未观看计算");
        Text("StartHint",active>0?"已跟踪 "+active+" 门课程，选择课程并为科目命名。":"先添加课程，再按科目整理学习进度。");
        Find<Button>("StartSubject").Content=active>0?"＋ 添加科目":"添加课程";
        var row=rows.FirstOrDefault(x=>x.Subject==selectedSubject);
        Text("CourseHeading",row==null?"我的课程":row.Name);
        Text("SubjectSummary",row==null?"":row.Finished+"     ·     "+row.Percent+"     ·     "+row.Remaining);
        return row==null?data.courses.Where(c=>c.active).ToArray():row.Courses;
    }
    void Edit(Subject subject,string initialCourse=null){
        editingSubject=subject;
        Show("Overview",false);Show("CoursePage",false);Show("Editor",true);Show("PhoneBand",false);
        Show("DeleteSubject",subject!=null);
        Text("EditorTitle",subject==null?"添加科目":"编辑科目");
        var field=Find<TextBox>("SubjectName");
        field.Text=subject==null?"":subject.Name;
        var order=Find<ComboBox>("Order");
        order.ItemsSource=Enumerable.Range(1,subjects.Count+(subject==null?1:0));
        order.SelectedIndex=subject==null?subjects.Count:subjects.IndexOf(subject);
        var panel=Find<StackPanel>("Bindings");
        panel.Children.Clear();
        boxes.Clear();aliases.Clear();
        foreach(var course in data.courses){
            string alias="";
            bool linked=course.id==initialCourse || subject!=null && subject.Links.TryGetValue(course.id,out alias);
            if(!course.active && !linked)continue;
            var box=new CheckBox{IsChecked=linked,VerticalAlignment=VerticalAlignment.Center,
                Content=new TextBlock{Text=course.title+(course.active?"":"（已停止跟踪）"),TextWrapping=TextWrapping.Wrap}};
            var input=new TextBox{Text=alias??"",MaxLength=60,Width=156,VerticalContentAlignment=VerticalAlignment.Center,
                Height=34,FontSize=15,Background=Brushes.Transparent,BorderThickness=new Thickness(0),
                ToolTip="课程简称，留空使用原标题",IsEnabled=linked};
            box.Checked+=delegate{input.IsEnabled=true;};
            box.Unchecked+=delegate{input.IsEnabled=false;};
            boxes.Add(course.id,box);aliases.Add(course.id,input);
            var line=new DockPanel{Margin=new Thickness(0,5,8,5)};
            var right=new StackPanel{Margin=new Thickness(16,0,0,0),VerticalAlignment=VerticalAlignment.Center};
            right.Children.Add(new TextBlock{Text="课程简称（选填）",Foreground=(Brush)window.Resources["Sub"],FontSize=12});
            right.Children.Add(new Border{Child=input,Background=(Brush)window.Resources["Paper"],CornerRadius=new CornerRadius(9),
                Padding=new Thickness(8,0,8,0),Margin=new Thickness(0,3,0,0)});
            DockPanel.SetDock(right,Dock.Right);
            line.Children.Add(right);line.Children.Add(box);
            panel.Children.Add(line);
        }
        field.Focus();
    }
    void Commit(bool delete){
        try{
            var changed=new List<Subject>(subjects);
            changed.Remove(editingSubject);
            if(delete){
                if(MessageBox.Show(window,"删除「"+editingSubject.Name+"」？课程和观看记录会保留。","学习计划",
                    MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            }else{
                string name=Find<TextBox>("SubjectName").Text.Trim();
                if(name.Length==0){Text("Status","请填写科目名称");return;}
                if(changed.Any(s=>String.Equals(s.Name,name,StringComparison.OrdinalIgnoreCase))){
                    Text("Status","已有同名科目，请换一个名称");return;
                }
                var links=boxes.Where(kv=>kv.Value.IsChecked==true).ToDictionary(kv=>kv.Key,kv=>aliases[kv.Key].Text.Trim());
                changed.Insert(Find<ComboBox>("Order").SelectedIndex,new Subject{Name=name,Links=links});
            }
            SaveSubjects(changed);
            Navigate("Home",null);
        }catch(Exception ex){Text("Status","保存失败    "+ex.Message);}
    }
}
