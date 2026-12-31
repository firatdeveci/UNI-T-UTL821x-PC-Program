using System;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using System.Threading.Tasks;
namespace UniLoad {
 public sealed class ListStep {
    public decimal Value,Cutoff;
    public int Milliseconds=1000;
    public ListStep Copy(){return (ListStep)MemberwiseClone();}
 }
 public sealed class StepList {
    public LoadMode Mode;
    public bool Continuous;
    public ListStep[] Rows=Enumerable.Range(0,16).Select(i=>new ListStep()).ToArray();
    public int Count=10, Repeat=1;
    public StepList Copy(){return new StepList{Rows=Rows.Select(x=>x.Copy()).ToArray(),Count=Count,Repeat=Repeat,Mode=Mode,Continuous=Continuous};}
    public void Validate(bool dual){
        if(Count<1||Count>16||(!Continuous&&(Repeat<1||Repeat>99999)))throw new ArgumentException("1–16 / 1–99999");
        decimal min=LoadModes.Minimum(Mode),max=LoadModes.Maximum(Mode,dual);
        for(int i=0;i<Count;i++){
            var x=Rows[i];
            if(x.Value<min||x.Value>max||x.Value!=LoadModes.Quantize(Mode,x.Value)||(x.Value==0&&Mode!=LoadMode.CC)||
               x.Milliseconds<250||x.Milliseconds>99999||x.Cutoff<0||x.Cutoff>150)
                throw new ArgumentException((I18n.English?"Invalid step ":"Geçersiz adım ")+(i+1)+" · "+(min>0?min+" ≤ ":"")+Mode+" ≤ "+max+" "+LoadModes.Unit(Mode)+" · 250–99999 ms");
        }
    }
 }
 public sealed partial class LoadTestController {
    private async Task ExecuteList(int ch,StepList list,Run run){
        var token=run.Cancel.Token;
        string error=null,reason="Tamamlandı";
        var clock=new Stopwatch();
        int index=1,cycle=1;
        try {
            var mode=list.Mode;
            decimal peak=list.Rows.Take(list.Count).Max(x=>x.Value);
            await connection.PrepareTestAsync(ch,false,token,mode,listRange:true);
            var baseline=await connection.ReadControlledFrameAsync(ch,token);
            double voltage=baseline.Sample.Voltage;
            if(!MeasurementSample.IsFinite(voltage))throw new FormatException("MEAS:REAL?");
            bool enabled=false,cut=false,dual=connection.IsDual;
            string overPower=null;
            double powerLimit=LoadModes.PowerLimit(mode,dual);
            double last=0;
            for(cycle=1;!cut&&(list.Continuous||cycle<=list.Repeat);cycle++)
            for(index=1;index<=list.Count;index++){
                token.ThrowIfCancellationRequested();
                var x=list.Rows[index-1];
                if(x.Cutoff>0&&voltage<=(double)x.Cutoff){cut=true;break;}
                bool enable=!enabled&&x.Value>0;
                var setting=await connection.SetReferenceAsync(ch,(double)x.Value,enable,token,mode);
                enabled|=enable;
                clock.Start();
                lock(run.Sync){
                    run.State.Mode=mode;run.State.ListIndex=index;run.State.ListCycle=cycle;
                    run.State.VerifiedA=setting.ReadbackA;
                    run.State.TargetA=mode==LoadMode.CC?(double)peak:0;
                }
                Publish(ch,run,null);
                for(int due=250;due<=x.Milliseconds;){
                    double elapsed=(Stopwatch.GetTimestamp()-setting.TickTimestamp)*1000.0/Stopwatch.Frequency;
                    if(due>elapsed)await Task.Delay((int)Math.Ceiling(due-elapsed),token);
                    var frame=await connection.ReadControlledFrameAsync(ch,token);
                    var sample=frame.Sample;
                    voltage=sample.Voltage;
                    if(!MeasurementSample.IsFinite(voltage)||!MeasurementSample.IsFinite(sample.Current)||!MeasurementSample.IsFinite(sample.Power))throw new FormatException("MEAS:REAL?");
                    sample.TimeSeconds=clock.Elapsed.TotalSeconds;
                    lock(run.Sync){
                        run.State.ElapsedSeconds=sample.TimeSeconds;
                        run.State.CapacityAh+=Math.Max(0,sample.Current)*(sample.TimeSeconds-last)/3600;
                    }
                    last=sample.TimeSeconds;
                    Publish(ch,run,sample);
                    if(sample.Power>powerLimit){overPower=LoadModes.PowerStop(sample.Power,dual);cut=true;break;}
                    if(x.Cutoff>0&&voltage<=(double)x.Cutoff){cut=true;break;}
                    due+=250;
                    while(due<=x.Milliseconds && due-(Stopwatch.GetTimestamp()-setting.TickTimestamp)*1000.0/Stopwatch.Frequency<100)due+=250;
                }
                if(cut)break;
                double remaining=x.Milliseconds-(Stopwatch.GetTimestamp()-setting.TickTimestamp)*1000.0/Stopwatch.Frequency;
                if(remaining>0)await Task.Delay((int)Math.Ceiling(remaining),token);
            }
            if(cut)reason=(overPower??"Kesme gerilimi")+" · #"+index;
        }catch(OperationCanceledException){reason="Kullanıcı durdurdu";}
        catch(Exception ex){reason="Test hatası";error="#"+index+" ×"+cycle+" · "+ex.Message;}
        bool off=false;
        try{await connection.StopControlledChannelAsync(ch);off=true;}
        catch(Exception ex){error+=" OFF: "+ex.Message;reason="OFF doğrulanamadı";}
        lock(run.Sync){run.State.OutputOffConfirmed=off;run.State.IsRunning=false;run.State.Error=error;run.State.StopReason=reason;run.State.ElapsedSeconds=clock.Elapsed.TotalSeconds;}
        Publish(ch,run,null);
    }
 }
 public sealed class ListDialog:Form {
    public StepList Result;
    public ListDialog(StepList original,int channel,bool dual){
        bool en=I18n.English;
        Text=(en?"List Test":"Liste Testi")+" · CH"+channel;
        ClientSize=new Size(520,616);FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=MinimizeBox=false;StartPosition=FormStartPosition.CenterParent;
        Font=new Font("Segoe UI",9);BackColor=UiTheme.Panel;ForeColor=UiTheme.Ink;
        LabelAt(en?"Load mode":"Yük Modu",18,12);
        var mode=Pick(18,33,new[]{"CC","CV","CR","CP"},original.Mode.ToString());
        LabelAt(en?"Steps":"Adım Sayısı",116,12);
        var count=Num(116,33,1,16,original.Count,0);
        LabelAt(en?"Repeats":"Tekrar",238,12);
        var repeat=Num(238,33,1,99999,original.Repeat,0);
        var continuous=new CheckBox{Text=en?"Continuous":"Sürekli",AutoSize=true,Location=new Point(365,36),Checked=original.Continuous};
        Controls.Add(continuous);
        continuous.CheckedChanged+=(s,e)=>SetEditable(repeat,!continuous.Checked);
        SetEditable(repeat,!continuous.Checked);
        LabelAt("#",20,77);
        var target=LabelAt("",75,77);
        LabelAt(en?"Time (ms)":"Süre (ms)",208,77);
        LabelAt(en?"Cutoff voltage (V)":"Kesme Gerilimi (V)",346,77);
        var draft=original.Copy();
        var save=new UiButton{Text=en?"Apply":"Uygula",Bounds=new Rectangle(390,570,112,33),BackColor=UiTheme.Blue,ForeColor=Color.White};
        var values=new FlexibleNumericUpDown[16];
        var times=new FlexibleNumericUpDown[16];
        var cuts=new FlexibleNumericUpDown[16];
        for(int i=0;i<16;i++){
            int row=i,y=101+i*27;var x=draft.Rows[i];
            var number=LabelAt((i+1).ToString("00"),20,y+3);
            values[i]=Num(75,y,0,999999,x.Value,LoadModes.DecimalPlaces(original.Mode));
            times[i]=Num(208,y,250,99999,x.Milliseconds,0);
            cuts[i]=Num(346,y,0,150,x.Cutoff,3);
            Action refresh=()=>{
                bool active=row<count.Value;
                number.ForeColor=active?UiTheme.Ink:UiTheme.LockedInk;
                SetEditable(values[row],active);
                SetEditable(times[row],active);
                SetEditable(cuts[row],active);
            };
            count.ValueChanged+=(s,e)=>refresh();refresh();
        }
        Action format=()=>{
            var m=(LoadMode)mode.SelectedIndex;
            target.Text=(en?"Target":"Hedef")+" ("+LoadModes.Unit(m)+")";
            foreach(var field in values)field.DecimalPlaces=LoadModes.DecimalPlaces(m);
        };
        format();mode.SelectedIndexChanged+=(s,e)=>format();
        LabelAt(en?"0 V disables cutoff for that step.":"0 V seçilirse o adımda gerilim kesimi uygulanmaz.",18,539);
        save.Click+=(s,e)=>{
            draft.Mode=(LoadMode)mode.SelectedIndex;draft.Continuous=continuous.Checked;
            draft.Count=(int)count.Value;draft.Repeat=(int)repeat.Value;
            for(int i=0;i<16;i++){
                draft.Rows[i].Value=LoadModes.Quantize(draft.Mode,values[i].Value);
                draft.Rows[i].Milliseconds=(int)times[i].Value;
                draft.Rows[i].Cutoff=cuts[i].Value;
            }
            try{draft.Validate(dual);Result=draft;DialogResult=DialogResult.OK;}
            catch(ArgumentException ex){MessageBox.Show(this,ex.Message,Text);}
        };
        var cancel=new UiButton{Text=en?"Cancel":"İptal",Bounds=new Rectangle(270,570,108,33),DialogResult=DialogResult.Cancel};
        Controls.Add(cancel);Controls.Add(save);CancelButton=cancel;AcceptButton=save;
    }
    static void SetEditable(FlexibleNumericUpDown field,bool active){
        field.SetInputEnabled(active);
        field.TabStop=active;
    }
    Label LabelAt(string t,int x,int y){var c=new Label{Text=t,AutoSize=true,Location=new Point(x,y)};Controls.Add(c);return c;}
    ComboBox Pick(int x,int y,string[] labels,string selected){var c=new ThemeComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Bounds=new Rectangle(x,y,76,24),BackColor=UiTheme.Panel,ForeColor=UiTheme.Ink};c.Items.AddRange(labels);c.SelectedItem=selected;Controls.Add(c);return c;}
    FlexibleNumericUpDown Num(int x,int y,decimal min,decimal max,decimal val,int digits){
        var c=new FlexibleNumericUpDown{Bounds=new Rectangle(x,y,103,24),Minimum=min,Maximum=max,DecimalPlaces=digits,Value=val,Increment=digits==0?1:0.1m,TextAlign=HorizontalAlignment.Right,BackColor=UiTheme.Panel,ForeColor=UiTheme.Ink};Controls.Add(c);return c;
    }
 }
}
