using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Automation;

internal sealed class CertificateRow {
 internal AutomationElement Element;
 internal string Key;
 internal bool Matches;
 internal bool? Selected;
}

// kcase sets a title starting with "선택됨" on every row. It is not a selection signal.
internal static class CertificateSelection {
 internal static bool Confirmed(IList<CertificateRow> rows,string key,bool equivalentDuplicates){
  var target=rows.SingleOrDefault(r=>r.Key==key);
  if(target==null||!target.Matches||target.Selected==false)return false;
  if(rows.Any(r=>r.Key!=key&&r.Selected==true))return false;
  if(target.Selected==true)return true;
  // With no exposed selection pattern the sole possible identity must be the target.
  return rows.Count==1||(equivalentDuplicates&&rows.All(r=>r.Matches));
 }
 internal static string Choose(IEnumerable<CertificateRow> rows,Func<string,bool> verify){
  foreach(var row in rows.Where(r=>r.Matches).OrderByDescending(r=>r.Selected==true)){
   if(verify(row.Key))return row.Key;
  }
  throw new SafeFailure("등록한 인증서를 확인하지 못했습니다. 인증서 목록과 저장 위치를 확인해 주세요.");
 }
}

internal static partial class Portal {
 static string selectedRowKey;
 static bool equivalentRows;
 static string verifiedDuplicateHash;
 static bool verifiedDetails;
 internal static bool? RowSelected(AutomationElement element){
  object pattern;
  if(element.TryGetCurrentPattern(SelectionItemPattern.Pattern,out pattern))
   return ((SelectionItemPattern)pattern).Current.IsSelected;
  if((element.Current.ClassName??"").Split(' ').Contains("kc-tableview-selected-row"))return true;
  return null;
 }
 static List<CertificateRow> Rows(PortalContext c,Settings s){
  var list=Id(Dialog(c),"kc_cert_list");
  if(list==null||list.Current.IsOffscreen)throw new SafeFailure("인증서 목록을 확인할 수 없습니다.");
  var rows=new List<CertificateRow>();
  foreach(var row in All(list,ControlType.DataItem)){
   var cells=All(row,ControlType.DataItem).Select(cell=>cell.Current.Name).ToArray();
   if(cells.Length==0)continue;
   var cert=CertificateRowData.Parse(cells);
   if(cert==null){
    if(cells.Length==4&&cells[2]=="만료일")continue;
    throw new SafeFailure("인증서 목록 형식이 달라 선택 상태를 확인할 수 없습니다.");
   }
   rows.Add(new CertificateRow{Element=row,Key=RuntimeKey(row),Matches=cert.Matches(s),Selected=RowSelected(row)});
  }
  return rows;
 }
 internal static AutomationElement CertificateRow(PortalContext c,Settings s){
  var matches=Rows(c,s).Where(r=>r.Matches).ToList();
  if(matches.Count!=1)throw new SafeFailure("등록 인증서를 하나로 확인할 수 없습니다. 업무 시작으로 다시 확인해 주세요.");
  return matches[0].Element;
 }
 internal static void ConfirmSelectedCertificate(PortalContext c,Settings s){
  var rows=Rows(c,s);
  string key=selectedRowKey;
  if(key==null&&rows.Count(r=>r.Matches)==1)key=rows.Single(r=>r.Matches).Key;
  if(!CertificateSelection.Confirmed(rows,key,selectedRowKey!=null&&equivalentRows))
   throw new SafeFailure("등록한 인증서의 선택 상태를 확인할 수 없습니다. 입력과 제출을 중단합니다.");
 }
 static PortalContext SelectRegisteredCertificate(Settings s,PortalContext initial,CertificateStorage location,PreparedCertificateStorage storage){
  RunTrace.Record(TraceEvent.CERTIFICATE_CHECK_BEGIN,TraceStage.CERTIFICATE_IDENTITY);
  var cert=CertificateIdentity.Verify(s,location);
  var rows=Rows(initial,s);
  int count=rows.Count(r=>r.Matches);
  if(count>1&&cert==null)throw new SafeFailure("중복 표시된 인증서의 공개 지문을 확인할 수 없습니다. 저장 위치를 확인하고 다시 등록해 주세요.");
  equivalentRows=count>1&&cert!=null&&!cert.RequiresDetails;
  verifiedDuplicateHash=equivalentRows?cert.Hash:null;
  verifiedDetails=cert!=null&&cert.RequiresDetails;
  RunTrace.Record(TraceEvent.CERTIFICATE_CHECK_COMPLETE,TraceStage.CERTIFICATE_IDENTITY);
  RunTrace.Record(TraceEvent.CERTIFICATE_CHECK_BEGIN,TraceStage.CERTIFICATE_SELECTION);
  Report("등록한 인증서의 선택 상태를 확인하고 있어요.");
  var c=initial;
  selectedRowKey=CertificateSelection.Choose(rows,key=>{
   c=FreshSecurity(c);
   if(storage!=null)ValidatePreparedStorage(storage,false);
   var current=Rows(c,s);
   var target=current.SingleOrDefault(r=>r.Matches&&r.Key==key);
   if(target==null)throw new SafeFailure("선택할 인증서가 바뀌었습니다.");
   if(!CertificateSelection.Confirmed(current,key,equivalentRows)){
    Native.Click(target.Element,c.Hwnd,workProcess);
    c=Wait(()=>{
     var fresh=Locate(s.Profile);
     if(fresh==null||!SecurityReady(fresh))return null;
     if(!Automation.Compare(initial.Doc,fresh.Doc))throw new SafeFailure("인증서 선택 중 문서가 바뀌었습니다.");
     return CertificateSelection.Confirmed(Rows(fresh,s),key,equivalentRows)?fresh:null;
    },3000,"등록한 인증서의 선택을 확인할 수 없어요. 포털에서 직접 확인해 주세요.",TraceStage.CERTIFICATE_SELECTION);
   }
   return cert==null||!cert.RequiresDetails||CheckDetails(c,cert);
  });
  c=FreshSecurity(c);ConfirmSelectedCertificate(c,s);
  if(storage!=null)ValidatePreparedStorage(storage,false);
  RunTrace.Record(TraceEvent.CERTIFICATE_CHECK_COMPLETE,TraceStage.CERTIFICATE_SELECTION);
  return c;
 }

 // Only for distinct certificates with identical display fields. Read the portal's own
 // detail view and close only its scoped Close button. Never invoke login confirmation.
 static bool CheckDetails(PortalContext c,SigningCertificate expected){
  const string error="인증서 상세 정보에서 발급자와 일련번호를 확인할 수 없습니다. 포털에서 직접 확인해 주세요.";
  Func<AutomationElement> view=()=>Id(c.Doc,"kc_dialog_viewCert");
  var prior=view();
  if(prior!=null&&!prior.Current.IsOffscreen)throw new SafeFailure(error);
  var open=All(Dialog(c),ControlType.Button).Where(b=>!b.Current.IsOffscreen&&b.Current.IsEnabled&&(b.Current.Name??"").Replace(" ","")=="인증서보기").ToList();
  if(open.Count!=1)throw new SafeFailure(error);
  Native.Click(open[0],c.Hwnd,workProcess);
  var panel=Wait(()=>{
   if(!SecurityReady(c))return null;
   var dialog=view();return dialog==null||dialog.Current.IsOffscreen?null:dialog;
  },5000,error,TraceStage.CERTIFICATE_SELECTION);
  var tabs=Id(panel,"kc_viewverify_tablist");
  if(tabs==null)throw new SafeFailure(error);
  var detail=All(tabs,ControlType.Text).Where(x=>!x.Current.IsOffscreen&&(x.Current.Name=="자세히"||x.Current.Name=="상세 정보"||x.Current.Name=="상세정보")).ToList();
  if(detail.Count!=1)throw new SafeFailure(error);
  Native.Click(detail[0],c.Hwnd,workProcess);
  var data=Wait(()=>{
   if(!SecurityReady(c))return null;
   var table=Id(panel,"kc_tab_detail");
   if(table==null||table.Current.IsOffscreen)return null;
   var entries=All(table,ControlType.DataItem).Select(r=>All(r,ControlType.DataItem).Select(x=>x.Current.Name).ToArray()).Where(a=>a.Length==2).ToList();
   var serial=entries.Where(a=>a[0]=="일련번호").ToList();
   var issuer=entries.Where(a=>a[0]=="발급자").ToList();
   return serial.Count==1&&issuer.Count==1?Tuple.Create(serial[0][1],issuer[0][1]):null;
  },5000,error,TraceStage.CERTIFICATE_SELECTION);
  var close=All(panel,ControlType.Button).Where(b=>!b.Current.IsOffscreen&&b.Current.IsEnabled&&b.Current.Name=="닫기").ToList();
  if(close.Count!=1)throw new SafeFailure(error);
  Native.Click(close[0],c.Hwnd,workProcess);
  Wait(()=>{var shown=view();return shown==null||shown.Current.IsOffscreen?c:null;},3000,error,TraceStage.CERTIFICATE_SELECTION);
  return expected.MatchesDetails(data.Item1,data.Item2);
 }
}
