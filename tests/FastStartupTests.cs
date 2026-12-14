using System;
using System.IO;
using System.Collections.Generic;
using System.Windows.Forms;

internal static class FastStartupTests {
 const string Sid="S-1-5-21-100-200-300-1001";
 sealed class Store:ILogonTaskStore {
  internal LogonTaskRecord Task;internal bool RejectCreate,RejectEnable,IgnoreDisable,RejectUpdateOnce,CorruptUpdateOnce;internal Action Created=()=>{};internal readonly List<string> Calls=new List<string>();
  public LogonTaskRecord Read(){return Task;}
  public void CreateDisabled(string xml){Calls.Add("CREATE_DISABLED");if(RejectCreate)throw new UnauthorizedAccessException();Task=new LogonTaskRecord{Xml=xml,Enabled=false};Created();}
  public void Update(string xml){Calls.Add("UPDATE");if(RejectUpdateOnce){RejectUpdateOnce=false;throw new UnauthorizedAccessException();}if(CorruptUpdateOnce){CorruptUpdateOnce=false;xml=xml.Replace("LeastPrivilege","HighestAvailable");}Task=new LogonTaskRecord{Xml=xml,Enabled=Task.Enabled,RunLevel=Task.RunLevel,LogonType=Task.LogonType};}
  public void Enable(bool on){Calls.Add(on?"ENABLE":"DISABLE");if(on&&RejectEnable)throw new UnauthorizedAccessException();if(on||!IgnoreDisable)Task.Enabled=on;}
  public void Remove(){Calls.Add("REMOVE");Task=null;}
 }
 static bool Refuses(Action operation){try{operation();return false;}catch(SafeFailure){return true;}}
 static StartupBackup Source(string root,string exe){return new StartupBackup(Path.Combine(root,"startup.lnk"),Path.Combine(root,"backup","startup.lnk"),exe);}
 static FastStartupController Controller(Store store,StartupBackup source,string exe,Func<bool> legacy=null){return new FastStartupController(store,source,Sid,exe,legacy??(()=>false),()=>{});}
 internal static void Run(Action<bool,string> check,string testRoot){
  string root=Path.Combine(testRoot,"fast-startup");Directory.CreateDirectory(root);string exe=Path.Combine(root,"teacher & test.exe");File.WriteAllText(exe,"TEST_NOT_EXECUTABLE");
  string xml=LogonTaskPolicy.Build(Sid,exe);
  string compact=xml;foreach(string tag in new[]{"<Enabled>true</Enabled>","<RunLevel>LeastPrivilege</RunLevel>","<StartWhenAvailable>false</StartWhenAvailable>","<RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>","<RunOnlyIfIdle>false</RunOnlyIfIdle>","<WakeToRun>false</WakeToRun>","<AllowStartOnDemand>true</AllowStartOnDemand>","<Hidden>false</Hidden>"})compact=compact.Replace(tag,"");
  check(LogonTaskPolicy.Valid(compact,Sid,exe),"fast/Windows registered XML may omit schema defaults without changing meaning");
  using(var current=System.Security.Principal.WindowsIdentity.GetCurrent()){
   string localXml=LogonTaskPolicy.Build(current.User.Value,exe).Replace("<UserId>"+current.User.Value+"</UserId>","<UserId>"+System.Security.SecurityElement.Escape(current.Name)+"</UserId>");
   check(LogonTaskPolicy.Valid(localXml,current.User.Value,exe)&&!LogonTaskPolicy.SameUser(current.Name,Sid),"fast/Windows account-name normalization resolves to exact intended SID");
  }
  check(new WindowsLogonTaskStore("TeacherWorkStart-Regression-Absent-"+Guid.NewGuid().ToString("N")).Read()==null,"fast/real scheduler missing-task read returns absent without writes");
  check(LogonTaskPolicy.Owned(xml,Sid,exe)&&LogonTaskPolicy.Valid(xml,Sid,exe),"fast/policy XML escapes executable and accepts only intended configuration");
  check(!LogonTaskPolicy.Owned(xml,"OTHER",exe)&&!LogonTaskPolicy.Owned(xml,Sid,exe+".other"),"fast/other user and executable are not owned");
  check(!LogonTaskPolicy.Owned(xml.Replace("--auto","--other"),Sid,exe)&&!LogonTaskPolicy.Owned("<!DOCTYPE x [<!ENTITY e SYSTEM 'file:///not-read'>]><x>&e;</x>",Sid,exe),"fast/other arguments and DTD rejected");
  foreach(string[] mutation in new[]{new[]{"LeastPrivilege","HighestAvailable"},new[]{"InteractiveToken","Password"},new[]{"IgnoreNew","Parallel"},new[]{"<Delay>PT10S</Delay>","<Delay>PT30S</Delay>"},new[]{"<Delay>PT10S</Delay>","<Delay>BAD</Delay>"},new[]{"<RunOnlyIfIdle>false","<RunOnlyIfIdle>true"},new[]{"<StartWhenAvailable>false","<StartWhenAvailable>true"},new[]{"<DisallowStartIfOnBatteries>false","<DisallowStartIfOnBatteries>true"},new[]{"<RunOnlyIfNetworkAvailable>false","<RunOnlyIfNetworkAvailable>true"},new[]{"</Settings>","<RestartOnFailure><Interval>PT1M</Interval><Count>3</Count></RestartOnFailure></Settings>"},new[]{"</LogonTrigger>","<Repetition><Interval>PT1M</Interval></Repetition></LogonTrigger>"},new[]{"</Triggers>","<BootTrigger><Enabled>true</Enabled></BootTrigger></Triggers>"}})
   check(!LogonTaskPolicy.Valid(xml.Replace(mutation[0],mutation[1]),Sid,exe),"fast/reject changed policy "+mutation[0]);

  string active=Path.Combine(root,"startup.lnk"),backup=Path.Combine(root,"backup","startup.lnk");ShortcutFile.Write(active,exe,"--auto","ORIGINAL_TEST");byte[] original=File.ReadAllBytes(active);
  var source=Source(root,exe);var store=new Store();var controller=Controller(store,source,exe);
  store.Created=()=>{if(!File.Exists(active)||store.Task.Enabled)throw new Exception("staging order");};
  controller.Enable();
  check(controller.IsFast&&!File.Exists(active)&&File.Exists(backup)&&Convert.ToBase64String(File.ReadAllBytes(backup))==Convert.ToBase64String(original),"fast/stage disabled task then preserve exact Startup bytes and enable only scheduler");
  int calls=store.Calls.Count;controller.Enable();check(store.Calls.Count==calls,"fast/repeated enable is idempotent");
  controller.Remove();source.Restore();check(store.Task==null&&File.Exists(active)&&Convert.ToBase64String(File.ReadAllBytes(active))==Convert.ToBase64String(original),"fast/internal failure-recovery backup preserves exact original bytes");
  controller.Enable();controller.Remove();check(store.Task==null&&!File.Exists(active)&&File.Exists(backup),"fast/off removes both active modes but retains backup");

  source.Restore();var blocked=new Store{RejectCreate=true};
  check(Refuses(()=>Controller(blocked,source,exe).Enable())&&File.Exists(active)&&blocked.Task==null,"fast/policy denied creation leaves original Startup active");
  var failedEnable=new Store{RejectEnable=true};check(Refuses(()=>Controller(failedEnable,source,exe).Enable())&&File.Exists(active)&&failedEnable.Task==null,"fast/enable failure rolls back task and restores Startup");
  var foreign=new Store{Task=new LogonTaskRecord{Xml=xml.Replace(LogonTaskPolicy.Marker,"OTHER_APP"),Enabled=true}};
  var other=Controller(foreign,source,exe);check(Refuses(()=>other.Enable())&&Refuses(()=>other.Remove())&&foreign.Calls.Count==0&&File.Exists(active),"fast/unowned task is never overwritten disabled or deleted");
  var altered=new Store{Task=new LogonTaskRecord{Xml=xml.Replace("LeastPrivilege","HighestAvailable"),Enabled=true}};
  check(Refuses(()=>Controller(altered,source,exe).Enable())&&altered.Calls.Count==0&&File.Exists(active),"fast/manually changed task policy not silently overwritten");
  var elevated=new Store{Task=new LogonTaskRecord{Xml=compact,Enabled=true,RunLevel=1}};
  check(!Controller(elevated,source,exe).IsFast&&Refuses(()=>Controller(elevated,source,exe).Enable())&&elevated.Calls.Count==0,"fast/effective COM principal privilege checked even when XML omits RunLevel");
  var legacy=new Store();check(Refuses(()=>Controller(legacy,source,exe,()=>true).Enable())&&legacy.Calls.Count==0,"fast/legacy Run conflict does not add duplicate startup");
  ShortcutFile.Write(active,exe,"--other","FOREIGN_TEST");var collision=new Store();
  check(Refuses(()=>Controller(collision,source,exe).Enable())&&collision.Calls.Count==0,"fast/foreign Startup shortcut preserved before scheduler write");
  File.Delete(active);source.Restore();ShortcutFile.Write(active,exe,"--auto","CHANGED_BUT_OWNED_TEST");
  check(Refuses(()=>Controller(new Store(),source,exe).Enable())&&File.Exists(active),"fast/different preexisting backup and shortcut both preserved");
  File.Delete(active);source.Restore();var cannotDisable=new Store();var uncooperative=Controller(cannotDisable,source,exe);uncooperative.Enable();cannotDisable.IgnoreDisable=true;
  check(Refuses(()=>uncooperative.Remove())&&!File.Exists(active)&&cannotDisable.Task.Enabled,"fast/failed scheduler disable never adds Startup duplicate");
  cannotDisable.IgnoreDisable=false;uncooperative.Remove();source.Restore();

  string clean=Path.Combine(root,"new-user");Directory.CreateDirectory(clean);var noPrior=Source(clean,exe);var noTask=new Store();var newUser=Controller(noTask,noPrior,exe);newUser.Enable();newUser.Remove();
  check(!File.Exists(Path.Combine(clean,"startup.lnk"))&&noTask.Task==null&&typeof(FastStartupController).GetMethod("Restore",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)==null,"fast/user-facing classic Startup restore removed without creating legacy links");
  string immediate=xml.Replace("<Delay>PT10S</Delay>","<Delay>PT0S</Delay>"),omitted=immediate.Replace("<Delay>PT0S</Delay>","");
  check(xml.Contains("<Delay>PT10S</Delay>")&&!LogonTaskPolicy.Valid(immediate,Sid,exe)&&LogonTaskPolicy.Valid(immediate,Sid,exe,true)&&LogonTaskPolicy.Valid(omitted,Sid,exe,true),"delay/new tasks require ten seconds and old zero or omitted delay is accepted only for migration");
  foreach(string prior in new[]{immediate,omitted}){var old=new Store{Task=new LogonTaskRecord{Xml=prior,Enabled=true}};var upgrade=Controller(old,noPrior,exe);bool recognized=upgrade.IsFast&&upgrade.NeedsDelayUpdate;upgrade.Enable();check(recognized&&!upgrade.NeedsDelayUpdate&&upgrade.IsFast&&old.Calls.Count==1&&old.Calls[0]=="UPDATE"&&LogonTaskPolicy.Valid(old.Task.Xml,Sid,exe),"delay/owned immediate task updated in place without disabling deleting or creating Startup");int unchanged=old.Calls.Count;upgrade.Enable();check(old.Calls.Count==unchanged,"delay/repeated ten-second enable is idempotent");}
  var disabled=new Store{Task=new LogonTaskRecord{Xml=immediate,Enabled=false}};Controller(disabled,noPrior,exe).Enable();check(disabled.Task.Enabled&&disabled.Calls.Count==2&&disabled.Calls[0]=="UPDATE"&&disabled.Calls[1]=="ENABLE","delay/disabled owned task migrates before explicit enable");
  foreach(bool corrupt in new[]{false,true}){var failing=new Store{Task=new LogonTaskRecord{Xml=immediate,Enabled=true},RejectUpdateOnce=!corrupt,CorruptUpdateOnce=corrupt};check(Refuses(()=>Controller(failing,noPrior,exe).Enable())&&failing.Task.Xml==immediate&&failing.Task.Enabled&&failing.Calls.Count==2&&!File.Exists(Path.Combine(clean,"startup.lnk")),"delay/update failure or invalid readback restores original task without alternate startup registration");}
  var earlyXml=LogonTaskPolicy.Build(Sid,exe,true);
  check(earlyXml.Contains("<Arguments>--auto --early</Arguments>")&&LogonTaskPolicy.Valid(earlyXml,Sid,exe,false,true)&&!LogonTaskPolicy.Valid(earlyXml,Sid,exe),"delay/early task is distinct from the ten second policy");
  check(!LogonTaskPolicy.Valid(earlyXml.Replace("PT0S","PT30S"),Sid,exe,true,true)&&!LogonTaskPolicy.Owned(earlyXml.Replace("--early","--other"),Sid,exe),"delay/unknown early delay and arguments are rejected");
  var earlyStore=new Store{Task=new LogonTaskRecord{Xml=xml,Enabled=true}};
  var early=Controller(earlyStore,noPrior,exe);
  early.Enable(true);early.Enable(true);
  check(early.IsFast&&early.IsEarly&&earlyStore.Calls.Count==1&&earlyStore.Calls[0]=="UPDATE","delay/explicit early registration upgrades once without a second task");
  early.Enable(false);
  check(early.IsFast&&!early.IsEarly&&LogonTaskPolicy.Valid(earlyStore.Task.Xml,Sid,exe),"delay/explicit ten second registration restores classic timing");
  var broken=new Store{Task=new LogonTaskRecord{Xml=xml,Enabled=true},CorruptUpdateOnce=true};
  check(Refuses(()=>Controller(broken,noPrior,exe).Enable(true))&&broken.Task.Xml==xml&&broken.Task.Enabled,"delay/early verification failure rolls back to the exact original task");
  var custom=new Store{Task=new LogonTaskRecord{Xml=xml.Replace("PT10S","PT30S"),Enabled=true}};check(Refuses(()=>Controller(custom,noPrior,exe).Enable())&&custom.Calls.Count==0,"delay/custom nonzero delay is never overwritten as legacy");
  using(var form=new MainWindow(new Settings(),()=>{})){
   int buttons=0,restore=0,modes=0;foreach(Control control in form.Controls){if(control is Button&&(control.Text.Contains("자동 시작")||control.Text=="10초 지연 적용"))buttons++;if(control.Text.Contains("기존 방식"))restore++;if(control is ComboBox&&control.AccessibleName=="자동 시작 후 동작")modes++;}
   check(buttons==1&&restore==0&&modes==0,"fast/home exposes a single startup settings entry without clutter or registration writes");
  }
 }
}
