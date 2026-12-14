using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;

// Only public signing certificates in the selected GPKI store. No key files,
// recursive scans, other drives, certificate import or online chain requests.
internal sealed class SigningCertificate {
 internal string User,Expiry,Issuer,Hash,Serial,IssuerDn;
 internal bool RequiresDetails;
 internal bool Matches(CertificateInfo row){
  return row.User==User&&row.Expiry==Expiry&&row.Issuer==Issuer;
 }
 internal static SigningCertificate Read(byte[] data){
  if(X509Certificate2.GetCertContentType(data)!=X509ContentType.Cert)throw new CryptographicException();
  using(var cert=new X509Certificate2(data))
  using(var sha=SHA256.Create()){
   if(cert.HasPrivateKey||!cert.RawData.SequenceEqual(data))throw new CryptographicException();
   var policy=cert.Extensions["2.5.29.32"];
   // The portal maps policy OIDs to display names, not the issuing CA's CN.
   if(policy==null||!Regex.IsMatch(policy.Format(false),@"(?<![\d.])1\.2\.410\.100001\.5\.3(?:\.1(?:\.[13579])?)?(?![\d.])"))return null;
   return new SigningCertificate{
    User=cert.GetNameInfo(X509NameType.SimpleName,false),
    Expiry=cert.NotAfter.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),Issuer="교육부",
    Hash=BitConverter.ToString(sha.ComputeHash(cert.RawData)).Replace("-",""),
    Serial=cert.SerialNumber,IssuerDn=cert.Issuer
   };
  }
 }
 internal bool MatchesDetails(string serial,string issuer){
  string value=Regex.Replace(serial??"",@"[\s:-]","").ToUpperInvariant();
  if(value.StartsWith("0X"))value=value.Substring(2);
  if(!Regex.IsMatch(value,@"\A[0-9A-F]{1,42}\z")||value.TrimStart('0')!=Serial.TrimStart('0'))return false;
  // Keep the complete ordered DN. Only normalize spacing after separators.
  return String.Equals(Regex.Replace((issuer??"").Trim(),@",\s*",","),Regex.Replace(IssuerDn,@",\s*",","),StringComparison.OrdinalIgnoreCase);
 }
}

internal static class CertificateIdentity {
 internal static List<SigningCertificate> Load(CertificateStorage location){
  string root=location.Media==CertificateStorage.Removable?location.Drive+@"\":Path.GetPathRoot(Environment.SystemDirectory);
  var found=new List<SigningCertificate>();
  bool entered=false;
  try{
   if(new DriveInfo(root).DriveType==DriveType.Network)throw new IOException();
   string dir=root;
   foreach(var part in new[]{"GPKI","Certificate","class2"}){
    dir=Path.Combine(dir,part);
    if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)throw new IOException();
   }
   entered=true;
   foreach(string file in Directory.EnumerateFiles(dir,"*_sig.cer",SearchOption.TopDirectoryOnly)){
    Portal.CheckCancel();
    var info=new FileInfo(file);
    if(!info.Name.EndsWith("_sig.cer",StringComparison.OrdinalIgnoreCase))continue;
    if((info.Attributes&FileAttributes.ReparsePoint)!=0||info.Length>65536)throw new IOException();
    var cert=SigningCertificate.Read(File.ReadAllBytes(file));
    if(cert!=null)found.Add(cert);
   }
  }catch(DirectoryNotFoundException){if(entered)throw Unavailable();return found;}
   catch(FileNotFoundException){if(!entered)return found;throw Unavailable();}
   catch(IOException){throw Unavailable();}
   catch(UnauthorizedAccessException){throw Unavailable();}
   catch(SecurityException){throw Unavailable();}
   catch(CryptographicException){throw Unavailable();}
  return found;
 }
 static SafeFailure Unavailable(){return new SafeFailure("공개 인증서 파일을 확인할 수 없습니다. 저장 위치와 드라이브를 확인해 주세요.");}
 internal static List<SigningCertificate> Candidates(IEnumerable<SigningCertificate> source,CertificateInfo row){
  return source.Where(c=>c.Matches(row)).GroupBy(c=>c.Hash).Select(g=>g.First()).ToList();
 }
 internal static List<CertificateInfo> Choices(IEnumerable<CertificateInfo> rows,List<SigningCertificate> source){
  var result=new List<CertificateInfo>();
  foreach(var row in rows){
   var matches=Candidates(source,row);
   if(matches.Count==0){
    if(row.Issuer!="교육부")result.Add(row);
    continue;
   }
   foreach(var cert in matches)result.Add(new CertificateInfo{User=row.User,Issuer=row.Issuer,Expiry=row.Expiry,PublicCertificate=cert});
  }
  if(result.Count==0)throw Unavailable();
  return result;
 }
 internal static SigningCertificate Resolve(List<SigningCertificate> source,CertificateInfo row,string hash){
  var matches=Candidates(source,row);
  if(!String.IsNullOrEmpty(hash)){
   var pinned=matches.SingleOrDefault(c=>c.Hash==hash);
   if(pinned==null)throw new SafeFailure("등록한 인증서 지문이 일치하지 않습니다. 저장 위치를 확인하거나 인증서를 다시 등록해 주세요.");
   pinned.RequiresDetails=matches.Count>1;
   if(matches.Any(x=>x.Hash!=hash&&pinned.MatchesDetails(x.Serial,x.IssuerDn)))throw new SafeFailure("발급자와 일련번호가 같은 인증서를 구분할 수 없습니다.");
   return pinned;
  }
  if(matches.Count>1)throw new SafeFailure("이름과 만료일이 같은 인증서가 여러 개입니다. 다시 등록할 때 지문을 확인하고 선택해 주세요.");
  if(matches.Count==0&&row.Issuer=="교육부")throw Unavailable();
  return matches.SingleOrDefault();
 }
 internal static SigningCertificate Verify(Settings s,CertificateStorage location){
  if(String.IsNullOrEmpty(s.CertSha256)&&s.CertIssuer!="교육부")return null;
  var row=new CertificateInfo{User=s.CertUser,Expiry=s.CertExpiry,Issuer=s.CertIssuer};
  var source=Load(location);
  if(String.IsNullOrEmpty(s.CertSha256)&&Candidates(source,row).Count==0)return null;
  return Resolve(source,row,s.CertSha256);
 }
}
