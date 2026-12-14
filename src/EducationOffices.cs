using System;
using System.Collections.Generic;
using System.Linq;

// Fixed HTTPS allow-list transcribed from neisjuso.co.kr on 2026-12-02.
// The directory is never downloaded/executed by the installed app.
internal sealed class EducationOffice {
 internal readonly string Code,Name;
 internal EducationOffice(string code,string name){Code=code;Name=name;}
 internal string Host {get{return Code+".eduptl.kr";}}
 internal string NeisHost {get{return Code+".neis.go.kr";}}
 internal string KeduHost {get{return "klef."+Code+".go.kr";}}
 public override string ToString(){return Name;}
}
internal sealed class OfficeRegistration {
 public string User="",Expiry="",Issuer="",Sha256="",Media=CertificateStorage.HardDisk,Drive="";
 public bool Verified,Pending,Configured,RegistrationPending;
 internal static OfficeRegistration Capture(Settings s){return new OfficeRegistration{User=s.CertUser,Expiry=s.CertExpiry,Issuer=s.CertIssuer,Sha256=s.CertSha256,Media=s.CertMedia,Drive=s.CertDrive,Verified=s.Verified,Pending=s.PendingAttempt,Configured=s.CertStorageConfigured,RegistrationPending=s.RegistrationPending};}
 internal void Restore(Settings s){s.CertUser=User;s.CertExpiry=Expiry;s.CertIssuer=Issuer;s.CertSha256=Sha256;s.CertMedia=Media;s.CertDrive=Drive;s.Verified=Verified;s.PendingAttempt=Pending;s.CertStorageConfigured=Configured;s.RegistrationPending=RegistrationPending;}
}
internal static class EducationOffices {
 internal static readonly EducationOffice[] All={
  new EducationOffice("gwe","강원교육청"),new EducationOffice("goe","경기교육청"),
  new EducationOffice("gne","경남교육청"),new EducationOffice("gbe","경북교육청"),
  new EducationOffice("gen","광주교육청"),new EducationOffice("dge","대구교육청"),
  new EducationOffice("dje","대전교육청"),new EducationOffice("pen","부산교육청"),
  new EducationOffice("sen","서울교육청"),new EducationOffice("sje","세종교육청"),
  new EducationOffice("use","울산교육청"),new EducationOffice("ice","인천교육청"),
  new EducationOffice("jne","전남교육청"),new EducationOffice("jbe","전북교육청"),
  new EducationOffice("jje","제주교육청"),new EducationOffice("cne","충남교육청"),
  new EducationOffice("cbe","충북교육청")
 };
 internal static EducationOffice Find(string code){return All.SingleOrDefault(x=>x.Code==code);}
 internal static string Origin(Settings s){
  if(String.IsNullOrEmpty(s.OfficeCode))return PortalConfig.Current.Origin;
  var office=Find(s.OfficeCode);if(office==null)throw new SafeFailure("저장된 교육청을 확인할 수 없습니다. 교육청을 다시 선택해 주세요.");return "https://"+office.Host;
 }
 internal static void Apply(Settings s){
  if(String.IsNullOrEmpty(s.OfficeCode))return; // Preserve legacy portal.config.json and Gangwon credentials.
  var office=Find(s.OfficeCode);if(office==null)throw new SafeFailure("저장된 교육청을 확인할 수 없습니다.");
  var old=PortalConfig.Current;PortalConfig.Current=new PortalConfig{Host=office.Host,BrowserProcess=old.BrowserProcess,PollIntervalMs=old.PollIntervalMs,TabSettleMs=old.TabSettleMs};
 }
 internal static void Select(Settings s,string code,Action persist){
  if(Find(code)==null)throw new SafeFailure("목록에 있는 교육청을 선택해 주세요.");
  string previousCode=s.OfficeCode,previousHost=new Uri(Origin(s)).Host;
  if(Find(code).Host==previousHost&&previousCode==code)return;
  var previous=OfficeRegistration.Capture(s);var registrations=s.OfficeRegistrations;
  s.OfficeRegistrations=new Dictionary<string,OfficeRegistration>(registrations??new Dictionary<string,OfficeRegistration>());
  s.OfficeRegistrations[previousHost]=previous;
  OfficeRegistration selected;s.OfficeCode=code;
  if(!s.OfficeRegistrations.TryGetValue(Find(code).Host,out selected)||selected==null)selected=new OfficeRegistration();
  selected.Restore(s);
  try{persist();}catch{s.OfficeCode=previousCode;previous.Restore(s);s.OfficeRegistrations=registrations;throw;}
  Apply(s);
 }
}
