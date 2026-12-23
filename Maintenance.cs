using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Mayday;
using Mayday.UI;
using Mayday.Flight;
using Mayday.Systems;
using Mayday.Service;
using Mirror;
using UnityEngine;
using Model=Mayday.UI.PlaneStatusModel;
using Part=Mayday.UI.PlanePart;

public sealed partial class HostPanel
{
    sealed class Job
    {
        public Part part;
        public string title;
        public Action fix;
        public string key => part+" / "+title;
    }
    List<Job> jobs=new List<Job>();
    string signature, pending;
    float confirmUntil, armedUntil;
    static PlayerNet Me => PlayerNet.Local;
    const BindingFlags InstanceMembers = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly FieldInfo engLRip = typeof(EngineUnit).GetField("lRip", InstanceMembers);
    static readonly MethodInfo engCowlFitted = typeof(EngineUnit).GetMethod("CowlOnFitted", InstanceMembers);
    static readonly MethodInfo engBatFitted = typeof(EngineUnit).GetMethod("BatSetFitted", InstanceMembers);
    static readonly MethodInfo engPlugsNew = typeof(EngineUnit).GetMethod("PlugsNewQuiet", InstanceMembers);
    static readonly MethodInfo engFinishSwap = typeof(EngineUnit).GetMethod("ServerFinishSwap", InstanceMembers);
    static readonly MethodInfo elecBulbsNew = typeof(ElectricalSystem).GetMethod("ServerBulbsNew", InstanceMembers);
    static readonly MethodInfo lavBulbNew = typeof(LavSystem).GetMethod("BulbNew", InstanceMembers);
    static readonly MethodInfo galleyNewMachine = typeof(GalleySystem).GetMethod("LifeNewMachine", InstanceMembers);
    static void InstallCowl(EngineUnit e)
    {
        if(!e || e.Cowl!=CowlState.Missing) return;
        e.Networkcowl=CowlState.Closed;
        if(engLRip!=null) engLRip.SetValue(e,0f);
        e.NetworkcowlRipLeft=0f;
        engCowlFitted?.Invoke(e,null);
    }
    static void Work(Func<bool> needed,Func<float> step)
    {
        for(int i=0;i<12 && needed();i++) {
            float progress=step();
            if(progress>=1 || progress<=0) break;
        }
    }
    static void Fill(int i)
    {
        var fuel=SysRefs.Fuel;
        if(fuel) fuel.ServerAddFuel(i,fuel.FreeCapacity(i));
    }
    static bool IsDisposableTrash(Item it)
    {
        if(!it || !it.IsFree || !it.InWorld || it.IsHeld || it.InSocket) return false;
        if(it is CleaningRobot || it is ICargoStatus) return false;
        if(it is TrashBagItem || it is TrashItem) return true;
        var info=it.Info;
        if(info!=null && (info.noBin || info.tool || info.IsEquipment)) return false;
        if(it is WornPartItem wp && wp.Dead) return true;
        if(it.ItemId=="air_freshener") return it.Amount<=.01f;
        return TrashBin.IsTrash(it);
    }
    static string CleanCabin()
    {
        int messes=0, trash=0, bins=0;
        foreach(var m in new List<Mess>(Mess.All)) if(m){ m.ServerScrub(100,Me); messes++; }
        var items=new List<Item>();
        foreach(var kv in NetworkServer.spawned){
            var ni=kv.Value;
            if(ni && ni.TryGetComponent<Item>(out var it) && IsDisposableTrash(it)) items.Add(it);
        }
        foreach(var it in items) if(it){ it.ServerDestroy(); trash++; }
        foreach(var b in UnityEngine.Object.FindObjectsByType<TrashBin>(FindObjectsSortMode.None)) if(b && b.Fill>0){ b.ServerReset(); bins++; }
        return $"Cleaned {messes} messes, {trash} trash, {bins} bins.";
    }
    static void Douse()
    {
        foreach(var f in new List<FireNode>(FireNode.All)) if(f) f.ServerDouse(10,Me);
        for(int i=0;i<2;i++){
            var e=SysRefs.Engine(i);
            if(e && e.OnFire) e.ServerDouseFire(10,Me);
        }
    }
    void Scan()
    {
        var rows=new List<Job>();
        void Add(Part part,string title,Action fix) => rows.Add(new Job{part=part,title=title,fix=fix});
        foreach(var node in FireNode.All){
            if(!node || !node.TryGetFault(0,out var fire)) continue;
            Part part=Part.Cabin;
            for(int j=0;j<Model.StripCount;j++) if(Model.StripAt(j).key==fire.key) part=Model.StripPart(j);
            Add(part,"Extinguish fire",()=>{if(node) node.ServerDouse(10,Me);});
        }
        var fuel=SysRefs.Fuel;
        if(fuel && fuel.MainCapOpen) Add(Part.FuelCap,"Close fuel cap",()=>{
            if(fuel.MainCapOpen)fuel.ServerToggleCap(FuelSystem.MainCap,Me,Me.transform.position);
        });

        for(int i=0;i<2;i++){
            int side=i;
            var tank=i==0?Part.TankL:Part.TankR;
            var part=i==0?Part.EngineL:Part.EngineR;
            var e=SysRefs.Engine(i);
            if(fuel && fuel.Leaking(i)) Add(tank,"Seal fuel leak",()=>fuel.ServerFixLeak(side));
            if(fuel && Model.Tank(i)<.15f && fuel.FreeCapacity(i)>0) Add(tank,"Refill low tank",()=>Fill(side));
            if(!e) continue;
            if(e.OnFire) Add(part,"Extinguish engine",()=>e.ServerDouseFire(10,Me));
            if(e.Temp>=.85f) Add(part,"Cool engine",()=>e.ServerCool(.8f));
            if(e.OilLeaking) Add(part,"Seal oil leak",()=>e.ServerTapeOilLeak(Me,null,"host"));
            if(e.OilLow) Add(part,"Top up oil",()=>e.ServerPourOil(e.OilRoomLitres,Me));
            if(e.RepairJob) Add(part,"Repair engine",()=>Work(()=>e.RepairJob,()=>e.ServerHammerWhack(Me,10,true,EngineUnit.HammerFix.None)));
            if(e.Cowl==CowlState.Loose) Add(part,"Latch loose cowl",()=>e.ServerLatchCowl(Me));
            if(e.Cowl==CowlState.Missing) Add(part,"Install missing cowl",()=>InstallCowl(e));
            if(EngineUnit.BatteryLive && (!e.BatteryIn || e.BatteryBlocksStart || e.Battery01<EngineBoard.BatteryLowAt))
                Add(part,!e.BatteryIn?"Install engine battery":"Replace engine battery",()=>engBatFitted?.Invoke(e,new object[]{1f}));
            if(e.PlugsPlay && (e.PlugsDead>0 || e.PlugsShort || e.PlugsBlockStart || e.PlugOut(0) || e.PlugOut(1) || e.PlugOut(2)))
                Add(part,"Replace spark plugs",()=>engPlugsNew?.Invoke(e,null));
            if(e.NeedsKit || e.Swapping || e.OverhaulJob)
                Add(part,"Replace blown engine",()=>engFinishSwap?.Invoke(e,new object[]{Me,true}));
        }
        var elec=SysRefs.Elec;
        bool elecNeed=elec && (elec.ActiveCount>0 || !elec.PanelBatteryIn || !elec.PanelBatteryOk
            || elec.PartsOutBits!=0 || elec.NetworkfuseOk!=255
            || elec.ApModuleSeat!=ElectricalSystem.ApSeat.Fine || elec.ApModuleBurnt
            || elec.ApFuseBlown || elec.ApPlugOut || elec.ApAnyPlugDead
            || elec.BlazeBurning || elec.ApBlazeBurning);
        if(elecNeed) Add(Part.Power,"Restore electrical & AP",()=>elec.ServerFixAll());
        if(elec && elec.BulbBurstMask!=0) Add(Part.CabinLights,"Replace cabin bulbs",()=>elecBulbsNew?.Invoke(elec,new object[]{"host"}));
        var nav=NavScreenFault.Instance;
        if(nav && nav.Broken) Add(Part.Cockpit,"Repair navigation screen",()=>Work(()=>nav.Broken,()=>nav.ServerHammerWhack(Me,10,nav.transform.position)));
        var doors=SysRefs.Doors;
        if(doors) for(int i=0;i<=6;i++){
            var d=(DoorId)i;
            var part=Model.DoorPart(i);
            if(doors.IsJammed(d)) Add(part,"Unjam "+d,()=>Work(()=>doors.IsJammed(d),()=>doors.ServerUnjamTick(d,Me,10)));
            if(doors.IsLoose(d)) Add(part,"Secure "+d,()=>doors.ServerSecureLoose(d,Me));
        }
        var hull=SysRefs.Hull;
        if(hull){
            for(int i=0;i<HullSystem.Count;i++){
                int n=i;
                bool hole=hull.Breached(n);
                if(hole || hull.Damage(n)>.015f) Add(Model.PanelPart(i),(hole?"Seal breach":"Repair panel")+" / "+HullSystem.PanelNames[n],()=>{
                    if(hull.Breached(n)) hull.ServerTapeBreach(n);
                    hull.ServerCapDamage(n,0); hull.ServerPushNow();
                });
            }
            for(int i=0;i<7;i++){
                int n=i;
                if(hull.SectionOpen(n)) Add(Model.SectionPart(n),"Rebuild torn section",()=>hull.ServerSetSection(n,HullSystem.StageIntact,0));
            }
        }
        var plane=PlaneFlight.Instance;
        if(plane){
            for(int i=0;i<3;i++){
                int n=i;
                Part wheel=i==0?Part.GearL:i==1?Part.GearR:Part.GearNose;
                if(plane.WheelDamaged(n)) Add(wheel,"Repair tyre",()=>Work(()=>plane.WheelDamaged(n),()=>plane.ServerHammerWheel(n,Me,10,plane)));
                if(plane.GearJammed && plane.JammedWheel==n) Add(wheel,"Unjam gear (nearby)",()=>Work(()=>plane.GearJammed,()=>plane.ServerHammerGearLeg(n,Me,10,plane.GearLegFixPoint(n))));
            }
        }
        foreach(var a in KitchenAppliance.All)
            if(a && a.Jammed) Add(Part.Galley,"Repair "+a.Kind,()=>Work(()=>a.Jammed,()=>a.ServerHammerWhack(Me,10,a.transform.position)));
        var galley=GalleySystem.Instance;
        var coffee=CoffeeMachine.Main;
        if(galley && coffee && galley.Coffee.jammed) Add(Part.Galley,"Repair coffee machine",()=>Work(()=>galley.Coffee.jammed,()=>coffee.ServerHammerWhack(Me,10,coffee.transform.position)));
        if(galley) for(int m=0;m<3;m++){
            int idx=m;
            if(galley.LifeDead(idx)) Add(Part.Galley,"Replace "+GalleySystem.LifeName(idx),()=>galleyNewMachine?.Invoke(galley,new object[]{idx,Me,"host"}));
        }
        var lav=LavSystem.Instance;
        if(lav){
            if(lav.IsClogged) Add(Part.Lav,"Unclog toilet",()=>lav.ServerPlunge(Me,4));
            if(lav.LightBroken) Add(Part.Lav,"Fix lavatory light",()=>lav.ServerFixLight(Me));
            if(lav.BulbOut) Add(Part.Lav,"Replace lavatory bulb",()=>lavBulbNew?.Invoke(lav,new object[]{Me,false,"host"}));
            if(lav.Dirt>.1f) Add(Part.Lav,"Scrub lavatory",()=>lav.ServerBrush(Me,30));
        }
        for(int i=0;i<Model.StripCount;i++){
            var part=Model.StripPart(i);
            if(part>=Part.Count) continue;
            string label=Model.StripShortLabel(i);
            var word=Model.StripWord(i);
            if(word==PartWord.Ice && elec && !elec.DeiceSwitch){
                Add(part,"Enable de-icing",()=>elec.ServerSetSwitch(SwitchKind.Deice,true));
                continue;
            }
            if(rows.Exists(r=>r.part==part && r.fix!=null && Matches(r.title,word))) continue;
            Action fix=null;
            if(elec && (part==Part.Power || part==Part.Autopilot || part==Part.CabinLights) && word!=PartWord.Off)
                fix=()=>{elec.ServerFixAll(); if(elec.BulbBurstMask!=0) elecBulbsNew?.Invoke(elec,new object[]{"host"});};
            if(!rows.Exists(r=>r.part==part && r.title==label)) Add(part,label,fix);
        }
        jobs=rows;
        var key=string.Join("|",rows.Select(j=>j.key+(j.fix==null?"-":"+")).ToArray());
        if(key!=signature){signature=key;dirty=true;armedUntil=0;}
        if(pending!=null && Time.unscaledTime>=confirmUntil){
            status=rows.Exists(r=>r.key==pending)?"Still active. Check for a required part, access or another repair step.":"Cleared   /   "+pending;
            pending=null;
        }
    }
    static bool Matches(string action, PartWord word)
    {
        switch(word){
            case PartWord.Fire: return action.StartsWith("Extinguish");
            case PartWord.Hot: return action.StartsWith("Cool");
            case PartWord.Oil: return action.Contains("oil");
            case PartWord.Flat: return action.Contains("tyre");
            case PartWord.Low: return action.Contains("tank")||action.Contains("oil")||action.Contains("battery");
            case PartWord.Hole: case PartWord.Dent: return action.Contains("breach")||action.Contains("panel")||action.Contains("section");
            case PartWord.Jammed: case PartWord.Broken: return action.StartsWith("Repair")||action.StartsWith("Restore")||action.StartsWith("Un")||action.StartsWith("Fix")||action.StartsWith("Replace")||action.StartsWith("Install");
            case PartWord.Missing: return action.StartsWith("Install")||action.StartsWith("Replace")||action.StartsWith("Restore")||action.StartsWith("Rebuild");
            case PartWord.Open: return action.StartsWith("Close");
            default: return false;
        }
    }

    void FixAll()
    {
        if(armedUntil==0){
            armedUntil=Time.unscaledTime+4; dirty=true;
            status="Confirm to attempt all available repairs across every page.";
            return;
        }
        armedUntil=0; dirty=true; pending=null;
        int attempted=0, failed=0;
        foreach(var job in jobs){
            if(job.fix==null || !Host) continue;
            attempted++;
            try { job.fix(); } catch(Exception ex){failed++;Debug.LogError(ex);}
        }
        status=$"Attempted {attempted} repairs. Errors: {failed}. Check remaining issues.";
    }
    void Fix(Job job)
    {
        Run(()=>{
            job.fix();
            pending=job.key;confirmUntil=Time.unscaledTime+.85f;
            return "Checking   /   "+pending;
        });
    }
    void Aircraft()
    {
        Model.Want(6);Model.Update(Time.unscaledTime);
        if(nextScan==0){ Scan(); nextScan=Time.unscaledTime+.5f; }
        Box(26,98,586,564,Slate);
        Label(46,111,270,36,"AIRFRAME",19,Mint);
        flightState=Label(365,111,220,36,Model.Airborne?"IN FLIGHT":"ON GROUND",18,Muted,true);
        map=BlueprintView.Build(panel,"Aircraft",StatusInk.BpTab,BlueprintView.Show.Interior|BlueprintView.Show.GearAlways|BlueprintView.Show.TanksAlways|BlueprintView.Show.Grid);
        map.SetFrame(new Rect(38,155,562,438));
        map.Tick(Time.unscaledTime);
        telemetry=Label(38,605,562,42,"",19,White,true);
        Label(636,98,248,42,"Live issues   "+jobs.Count,24,White);
        Pager(jobs.Count,6,890,98);
        if(jobs.Count==0){
            Label(636,280,516,48,"No active faults reported",26,Mint,true);
            Label(636,330,516,44,"This view refreshes automatically.",20,Muted,true);
        }
        var marks=new List<Vector2>();
        for(int i=0;i<6 && page*6+i<jobs.Count;i++){
            Job job=jobs[page*6+i];
            int y=154+i*76;
            string number=(page*6+i+1).ToString();
            int color=job.fix==null?Muted:job.title.Contains("Extinguish")?Red:Amber;
            Action focus=()=>{map.Ring(job.part,2);status=Model.Name(job.part)+"   /   "+job.title;};
            Button(636,y,386,68,"",focus,Slate);
            Box(636,y,5,68,color);
            Label(646,y,47,68,number,22,color,true);
            Label(697,y+3,315,26,Loc.T(Model.PartKey(job.part)),17,Muted);
            Label(697,y+27,315,38,job.title,19,White);
            Button(1030,y,124,68,job.fix==null?"Locate":"Fix",job.fix==null?focus:()=>Fix(job),job.fix==null?Tile:Mint);
            var p=map.AnchorPx(job.part);
            p.x=Mathf.Clamp(p.x,62,573);p.y=Mathf.Clamp(p.y,177,554);
            Vector2 origin=p;
            int best=19;
            for(int dx=-3;dx<=3;dx++) for(int dy=-3;dy<=3;dy++){
                int dist=dx*dx+dy*dy;
                if(dist>=best)continue;
                Vector2 v=origin+new Vector2(42*dx,38*dy);
                if(v.x<60||v.x>576||v.y<175||v.y>572)continue;
                if(marks.Exists(m=>Mathf.Abs(m.x-v.x)<40 && Mathf.Abs(m.y-v.y)<36))continue;
                p=v;best=dist;
            }
            marks.Add(p);
            Button(p.x-18,p.y-16,36,32,number,focus,job.fix==null?Tile:color,job.title);
        }
        Label(636,612,310,52,"Select a number to locate it. Locate only = manual repair.",17,Muted,false,true);
        if(jobs.Exists(j=>j.fix!=null)) Button(956,618,198,44,armedUntil>0?"Confirm all":"Fix all available",FixAll,armedUntil>0?Amber:Tile);
    }
    UIText telemetry,flightState;
    void Controls()
    {
        void Card(int col,int row,string title,string description,Func<string> action)
        {
            int x=26+col*380,y=100+row*142;
            Button(x,y,368,130,"",()=>Run(action),Slate);
            Label(x+18,y+12,332,42,title,23,Mint);
            Label(x+18,y+54,332,64,description,19,Muted,false,true);
        }
        Card(0,0,"Refuel both tanks","Fill each tank to its current capacity.",()=>{if(!SysRefs.Fuel)return "Fuel system unavailable.";Fill(0);Fill(1);return "Refuel requested.";});
        Card(1,0,"Restore power","Repair electrical circuits and autopilot. Enables master and generators.",()=>SysRefs.Elec && SysRefs.Elec.ServerFixAll()?"Electrical system restored.":"No electrical changes.");
        Card(2,0,"Extinguish fires","Douse active fire nodes and both engines.",()=>{Douse();return "Fire suppression applied.";});
        for(int i=0;i<2;i++){
            int side=i;
            string wing=i==0?"Left":"Right";
            Card(i,1,wing+" engine oil","Fill available oil space on this engine.",()=>{
                var e=SysRefs.Engine(side);return e?$"Oil added   /   {e.ServerPourOil(e.OilRoomLitres,Me):0.0} L":"Engine unavailable.";
            });
            Card(i,2,wing+" engine cooling","Reduce engine temperature.",()=>{
                var e=SysRefs.Engine(side);if(!e)return "Engine unavailable.";e.ServerCool(.5f);return wing+" cooling applied.";
            });
            Card(i,3,i==0?"Seatbelt sign on":"Seatbelt sign off","Request a change to the cabin sign.",()=>{
                var f=PlaneFlight.Instance;if(!f)return "Flight controls unavailable.";
                f.ServerSetSeatbelt(Me,side==0,Me.transform.position);return "Seatbelt sign requested.";
            });
        }
        Card(2,1,"Restock kitchen","Request a top-up of galley supplies.",()=>GalleySystem.Instance?GalleySystem.Instance.ServerKitchenStockTopUp("host"):"Galley unavailable.");
        Card(2,2,"Clean cabin","Scrub messes, remove loose trash and empty bins.",CleanCabin);
        Card(2,3,"Wash exterior","Clear dirt on all hull panels.",()=>{
            var h=SysRefs.Hull;if(!h)return "Hull unavailable.";
            for(int i=0;i<HullSystem.Count;i++)h.ServerSetDirt(i,0);
            h.ServerPushNow();return "Exterior washed.";
        });
    }
}
