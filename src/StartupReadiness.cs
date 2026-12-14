using System;
using System.Runtime.InteropServices;
using System.Net.NetworkInformation;

// Windows logon is a separate readiness phase from portal login. This gate
// never touches Edge or credentials. It only confirms that the interactive
// desktop and network interface have settled. Both startup modes use this gate.
internal sealed class StartupReadinessGate {
 internal const int StableMs=1500;
 readonly Func<bool> ready;readonly int stable;long since=-1;
 internal StartupReadinessGate(Func<bool> isReady,int stableMilliseconds=StableMs){
  if(isReady==null)throw new ArgumentNullException("isReady");
  if(stableMilliseconds<0)throw new ArgumentOutOfRangeException("stableMilliseconds");
  ready=isReady;stable=stableMilliseconds;
 }
 internal bool Observe(long now){
  bool current;try{current=ready();}catch{current=false;}
  if(!current){since=-1;return false;}
  if(since<0||now<since)since=now;
  return now-since>=stable;
 }
 internal void Reset(){since=-1;}
}

internal static class StartupReadiness {
 [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
 internal static int RemainingMs(long elapsed){return elapsed>=10000?0:10000-(int)Math.Max(0,elapsed);}
 internal static void WaitForGuard(Func<long> elapsed,Action check,Action<int> pause){
  while(true){
   check();
   int remaining=RemainingMs(elapsed());
   if(remaining==0)return;
   pause(Math.Min(100,remaining));
  }
 }
 internal static bool IsReady(){
  return GetShellWindow()!=IntPtr.Zero&&Native.GetForegroundWindow()!=IntPtr.Zero&&NetworkInterface.GetIsNetworkAvailable();
 }
}
