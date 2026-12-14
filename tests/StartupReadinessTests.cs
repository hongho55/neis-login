using System;

internal static class StartupReadinessTests {
 internal static void Run(Action<bool,string> check){
  check(WindowFlow.LaunchWaitMs(true)==75000&&WindowFlow.LaunchWaitMs(false)==30000,"startup/only automatic logon gets a longer Edge window deadline");
  check(!new StartupReadinessGate(()=>{throw new InvalidOperationException();},0).Observe(0),"startup/probe failure cannot launch Edge");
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
