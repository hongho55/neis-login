using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal static class EducationOfficeTests {
 internal static int Preview(string path){
  using(var form=new MainWindow(new Settings(),()=>{}))using(var bitmap=new System.Drawing.Bitmap(form.Width,form.Height)){
   form.StartPosition=FormStartPosition.Manual;form.Location=new System.Drawing.Point(-32000,-32000);form.ShowInTaskbar=false;form.Opacity=0;form.Show();Application.DoEvents();
   form.DrawToBitmap(bitmap,new System.Drawing.Rectangle(0,0,bitmap.Width,bitmap.Height));bitmap.Save(path,System.Drawing.Imaging.ImageFormat.Png);
  }return 0;
 }
 internal static void Run(Action<bool,string> check){
  var saved=PortalConfig.Current;
  try{
   PortalConfig.Current=new PortalConfig();
   check(EducationOffices.All.Length==17&&EducationOffices.All.Select(x=>x.Code).Distinct().Count()==17,"office/17 unique fixed education offices from directory");
   check(EducationOffices.Find("evil") == null&&EducationOffices.All.All(x=>new Uri("https://"+x.Host).Host.EndsWith(".eduptl.kr")),"office/selection restricted to fixed HTTPS portal hosts");
   var serializer=new JavaScriptSerializer();
   var settings=serializer.Deserialize<Settings>("{\"CertUser\":\"TEST\",\"CertExpiry\":\"2099-01-01\",\"CertIssuer\":\"ISSUER\",\"Verified\":true,\"PendingAttempt\":true}");
   string originalTarget=settings.Target;EducationOffices.Apply(settings);
   check(PortalConfig.Current.Host=="gwe.eduptl.kr"&&settings.PendingAttempt&&settings.Verified,"office/legacy settings retain Gangwon pending and verification");
   EducationOffices.Select(settings,"sen",()=>{});
   check(settings.OfficeCode=="sen"&&PortalConfig.Current.Host=="sen.eduptl.kr"&&settings.CertUser==""&&!settings.Verified&&!settings.PendingAttempt,"office/new office starts with independent registration and portal");
   settings.CertUser="TEST";settings.CertExpiry="2099-01-01";settings.CertIssuer="ISSUER";
   check(originalTarget!=settings.Target,"office/credential target is bound to selected portal independently of shared certificate metadata");
   var requests=new List<string>();SystemLaunchRequests.Send(true,true,(name,host)=>requests.Add(host));
   check(requests.SequenceEqual(new[]{"sen.neis.go.kr","klef.sen.go.kr"}),"office/SSO menu verification uses selected office exact hosts");
   var reloaded=serializer.Deserialize<Settings>(serializer.Serialize(settings));EducationOffices.Apply(reloaded);
   check(reloaded.OfficeCode=="sen"&&PortalConfig.Current.Host=="sen.eduptl.kr","office/last selected office survives settings serialization and restart");
   EducationOffices.Select(reloaded,"gwe",()=>{});
   check(reloaded.Target==originalTarget&&reloaded.PendingAttempt&&reloaded.Verified,"office/return to original office restores registration and unresolved safety state");
   bool failed=false;try{EducationOffices.Select(reloaded,"goe",()=>{throw new IOException("TEST");});}catch(IOException){failed=true;}
   check(failed&&reloaded.Target==originalTarget&&reloaded.PendingAttempt&&PortalConfig.Current.Host=="gwe.eduptl.kr","office/persistence failure rolls back selection metadata and active URL");
   using(var form=new MainWindow(new Settings(),()=>{})){
    var choice=(ComboBox)typeof(MainWindow).GetField("officeChoice",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
    choice.SelectedItem=EducationOffices.Find("goe");
    check(choice.Items.Count==17&&PortalConfig.Current.Host=="goe.eduptl.kr","office/real main form dropdown changes the stored portal");
   }
  }finally{PortalConfig.Current=saved;}
 }
}
