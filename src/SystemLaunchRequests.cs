using System;
using System.Linq;

// A returned call means the official menu request was dispatched, not that
// the destination page loaded or authenticated. Never retries an uncertain call.
internal static class SystemLaunchRequests {
 internal static int Send(bool neis,bool kedu,Action<string,string> dispatch){
  int count=0;
  var office=EducationOffices.All.SingleOrDefault(x=>x.Host==PortalConfig.Current.Host)??EducationOffices.Find("gwe");
  if(neis){dispatch("나이스",office.NeisHost);count++;}
  if(kedu){dispatch("K-에듀파인",office.KeduHost);count++;}
  return count;
 }
}
