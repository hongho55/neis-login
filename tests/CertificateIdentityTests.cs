using System;
using System.Collections.Generic;
using System.Linq;

internal static class CertificateIdentityTests {
 static bool Blocked(Action test){try{test();return false;}catch(SafeFailure){return true;}}
 internal static void Run(Action<bool,string> check){
  var row=new CertificateInfo{User="Test",Expiry="2099-01-01",Issuer="교육부"};
  Func<char,string,SigningCertificate> make=(key,serial)=>new SigningCertificate{
   Hash=new string(key,64),User=row.User,Issuer=row.Issuer,Expiry=row.Expiry,Serial=serial,IssuerDn="CN=Test, O=Office"};
  var one=make('A',"11");var two=make('B',"AB12");
  var files=new List<SigningCertificate>{one,make('A',"11")};
  check(CertificateIdentity.Choices(new[]{row},files).Count==1,"identity/duplicate public files with identical hashes yield one choice");
  files.Add(two);
  var choices=CertificateIdentity.Choices(new[]{row},files);
  check(choices.Count==2&&choices.Select(x=>x.ToString()).Distinct().Count()==2,"identity/distinct hashes are individually selectable");
  check(Blocked(()=>CertificateIdentity.Resolve(files,row,"")),"identity/legacy ambiguous certificates require registration");
  check(Blocked(()=>CertificateIdentity.Resolve(files,row,new string('C',64))),"identity/missing registered fingerprint blocks fallback");
  var selected=CertificateIdentity.Resolve(files,row,two.Hash);
  check(selected==two&&selected.RequiresDetails&&selected.MatchesDetails("00:ab:12","CN=Test,O=Office"),"identity/pin with same visible fields requires matching serial and issuer");
  check(!selected.MatchesDetails("11",two.IssuerDn)&&!selected.MatchesDetails("AB12","CN=Other"),"identity/mismatched details are rejected");
  files.Add(make('C',"AB12"));
  check(Blocked(()=>CertificateIdentity.Resolve(files,row,two.Hash)),"identity/serial and issuer collisions fail closed");
  var settings=new Settings{CertUser=row.User,CertExpiry=row.Expiry,CertIssuer=row.Issuer};
  string old=settings.Target;settings.CertSha256=two.Hash;string stored=settings.Target;
  var saved=OfficeRegistration.Capture(settings);settings.CertSha256=one.Hash;
  check(old!=stored&&settings.Target!=stored,"identity/different fingerprints produce separate credential targets");
  saved.Restore(settings);check(settings.Target==stored,"identity/office restore preserves the pinned target");
  var rows=new[]{new CertificateRow{Key="other",Matches=false,Selected=true},new CertificateRow{Key="wanted",Matches=true}};
  check(!CertificateSelection.Confirmed(rows,"wanted",false),"identity/wrong selected row blocks input");
  rows[0].Selected=null;
  check(!CertificateSelection.Confirmed(rows,"wanted",false),"identity/no selection evidence with multiple identities blocks input");
  rows[1].Selected=true;
  check(CertificateSelection.Confirmed(rows,"wanted",false)&&!CertificateSelection.Confirmed(rows,"new",false),"identity/only the verified selected row passes");
  rows[0].Matches=true;rows[1].Selected=null;
  check(CertificateSelection.Confirmed(rows,"wanted",true)&&!CertificateSelection.Confirmed(rows,"wanted",false),"identity/only equivalent duplicate rows may omit selection evidence");
  check(CertificateSelection.Choose(rows,key=>key=="wanted")=="wanted"&&Blocked(()=>CertificateSelection.Choose(rows,key=>false)),"identity/check every matching candidate and refuse an unknown result");
 }
}
