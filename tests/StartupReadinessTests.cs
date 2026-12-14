using System;

internal static class StartupReadinessTests {
 internal static void Run(Action<bool,string> check){
  check(WindowFlow.LaunchWaitMs(true)==75000&&WindowFlow.LaunchWaitMs(false)==30000,"startup/only automatic logon gets a longer Edge window deadline");
  check(!new StartupReadinessGate(()=>{throw new InvalidOperationException();},0).Observe(0),"startup/probe failure cannot launch Edge");
  check(StartupReadiness.RemainingMs(0)==10000&&StartupReadiness.RemainingMs(3900)==6100&&StartupReadiness.RemainingMs(10000)==0&&StartupReadiness.RemainingMs(80000)==0,"startup/Edge startup overlaps the guard without another ten second wait");
  long now=8140;int pauses=0;
  StartupReadiness.WaitForGuard(()=>now,()=>{},ms=>{now+=ms;pauses++;});
  check(now==10000&&pauses==19,"startup/fast Edge waits only for the remainder");
  now=19800;StartupReadiness.WaitForGuard(()=>now,()=>{},ms=>now+=ms);
  check(now==19800,"startup/slow Edge continues immediately");
  now=700;bool stopped=false;
  try{StartupReadiness.WaitForGuard(()=>now,()=>{if(now>=800)throw new SafeFailure("cancel");},ms=>now+=ms);}
  catch(SafeFailure){stopped=true;}
  check(stopped&&now==800,"startup/stop interrupts early guard before portal interaction");
  Portal.BeginOperation();Portal.RequestStop();
  bool cancelled=false;try{Portal.Launch("INVALID");}catch(SafeFailure e){cancelled=e.Message.Contains("중단");}
  check(cancelled,"startup/stop prevents even Edge argument preparation");Portal.BeginOperation();
  var earlyGate=new StartupReadinessGate(()=>true);
  check(!earlyGate.Observe(0)&&!earlyGate.Observe(1499)&&earlyGate.Observe(1500),"startup/early launch requires a stable desktop and network");
  bool ready=false;var gate=new StartupReadinessGate(()=>ready,1000);
  check(!gate.Observe(0),"startup/desktop not ready does not start work");
  ready=true;check(!gate.Observe(100),"startup/ready requires a settling interval");
  check(!gate.Observe(999),"startup/settling interval is bounded and explicit");
  check(gate.Observe(1100),"startup/settled desktop starts work once");
  ready=false;check(!gate.Observe(1200),"startup/readiness loss resets the settling interval");
  ready=true;check(!gate.Observe(2000),"startup/recovery starts a fresh settling interval");
  check(gate.Observe(3000),"startup/recovery settles before work resumes");
  gate.Reset();check(!gate.Observe(3000),"startup/reset requires a new observation interval");
  check(!gate.Observe(2500),"startup/backwards clock never becomes prematurely ready");
 }

}
