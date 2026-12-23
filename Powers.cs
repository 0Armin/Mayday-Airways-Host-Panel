using System;
using System.Collections.Generic;
using System.Reflection;
using Mayday;
using Mayday.UI;
using Mayday.Players;
using Mayday.Systems;
using UnityEngine;
using UnityEngine.InputSystem;

public sealed partial class HostPanel
{
    const BindingFlags StaticMembers=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static;
    static readonly FieldInfo shieldPlayer=typeof(PlayerNet).GetField("HostPanelProtected",StaticMembers);
    static readonly FieldInfo shieldMotor=typeof(PlayerMotor).GetField("HostPanelProtected",StaticMembers);
    static readonly MethodInfo hold=typeof(DefibItem).GetMethod("HoldSpot",StaticMembers);
    static readonly MethodInfo airport=typeof(DefibItem).GetMethod("AirportSpot",StaticMembers);
    static bool ShieldReady=>shieldPlayer!=null && shieldMotor!=null;
    PlayerNet owner;
    PlayerRig flying;
    bool shield,cape,wasMotor,wasController,wasSteps;
    int speed=10;
    string amount="1000",roster;
    float nextCrew, nextLaser,beamUntil;
    Vector3 beamTarget;
    readonly LineRenderer[] beams=new LineRenderer[2];
    void InitPowers()
    {
        opacity=Mathf.Clamp(PlayerPrefs.GetInt("MaydayPanel.Opacity",95),40,100);
        menuScale=Mathf.Clamp(PlayerPrefs.GetInt("MaydayPanel.Size",90),65,100);
        Debug.Log("[HostPanel] Protection ready="+ShieldReady+" / defib spots="+(hold!=null && airport!=null));
    }
    void ResetPowers()
    {
        StopFlight(false);
        SetShield(false);
        owner=null;
        searching=false;
    }
    void SetShield(bool value)
    {
        shield=value && Host;
        if(ShieldReady){
            shieldPlayer.SetValue(null,shield?Me:null);
            shieldMotor.SetValue(null,shield && PlayerRig.Local?PlayerRig.Local.Motor:null);
        }
        if(shield && Me.IsStunned)Me.ServerClearStun();
    }
    static Vector3 SpawnPoint(PlayerNet patient,out float yaw)
    {
        int i=Mathf.Max(0,PlayerNet.All.IndexOf(patient));
        bool inside=DefibItem.WakesInHold(patient,out var site);
        var spot=inside?hold:airport;
        if(spot==null){yaw=0;return PlaneLayout.CabinSpawn(i);}
        object[] args=inside?new object[]{i,0f}:new object[]{site,i,0f};
        var pos=(Vector3)spot.Invoke(null,args);
        yaw=(float)args[args.Length-1];
        return pos;
    }
    string Rescue(PlayerNet patient,bool teleport)
    {
        if(!Host || !patient || !PlayerNet.All.Contains(patient) || patient.IsSpectator) return "Crew member unavailable.";
        if(teleport && patient!=Me)return "Only the host can use this teleport.";
        if(!teleport && !patient.IsDead)return "Already alive.";
        if(patient==Me)StopFlight(false);
        var pos=SpawnPoint(patient,out float yaw);
        bool dead=patient.IsDead;
        if(dead)patient.ServerRevive(pos,yaw,Me);
        else {patient.ServerClearStun();patient.ServerTeleport(pos,yaw);}
        dirty=true;
        return dead?"Revived "+patient.DisplayName:"Returned to the revive point.";
    }
    void StopFlight(bool settle)
    {
        var rig=flying;flying=null;cape=false;
        for(int i=0;i<2;i++) if(beams[i])Destroy(beams[i].gameObject);
        if(!rig)return;
        if(rig.Controller)rig.Controller.enabled=wasController;
        if(rig.Motor)rig.Motor.enabled=wasMotor;
        if(rig.Footsteps){rig.Footsteps.enabled=wasSteps;rig.Footsteps.ResetTracking();}
        if(settle && rig.Motor && rig.Look && !rig.Net.IsDead)
            rig.Motor.Teleport(rig.transform.position,rig.Look.Yaw,true);
    }
    string Fly(bool hero)
    {
        dirty=true;
        if(flying && cape==hero){StopFlight(true);return "Flight off. Normal gravity restored.";}
        if(Me.IsDead || Me.IsSeated || Me.Tethered || PlayerBossGrabbed.Hangs(Me))return "Stand up and detach before flying.";
        var rig=PlayerRig.Local;
        if(!rig || !rig.Motor || !rig.Look || !rig.Controller)return "Player rig unavailable.";
        if(!flying){
            if(!rig.Motor.enabled || !rig.Controller.enabled)return "Finish the current action first.";
            flying=rig;
            wasMotor=rig.Motor.enabled;wasController=rig.Controller.enabled;
            wasSteps=rig.Footsteps && rig.Footsteps.enabled;
            rig.Motor.PlaceAt(rig.transform.position);
            rig.Motor.enabled=false; rig.Controller.enabled=false;
            if(rig.Footsteps)rig.Footsteps.enabled=false;
        }
        cape=hero;
        if(!cape)foreach(var b in beams)if(b)b.enabled=false;
        return hero?"Cape powers on. Press L for a damaging beam.":"Flight on. F7 lands, F10 returns to spawn.";
    }
    void TickPowers()
    {
        if(!Host || !UIState.InGameplay || owner!=Me){
            if(!ReferenceEquals(owner,null) || shield || !ReferenceEquals(flying,null))ResetPowers();
            if(!Host || !UIState.InGameplay)return;
            owner=Me;
        }
        try {
            var rig=PlayerRig.Local;
            if(!rig || rig.Net!=Me || Me.IsSpectator){if(flying || shield)ResetPowers();return;}
            var keys=Keyboard.current;
            if(!open && !UIState.BlocksGameplay && keys!=null && keys[Key.F10].wasPressedThisFrame){Notify(Rescue(Me,true));return;}
            if(Me.IsDead){
                if(flying)StopFlight(false);
                if(shield)Notify(Rescue(Me,false));
                return;
            }
            if(shield && !flying && rig.Environment && rig.Motor && !Me.IsSeated && !rig.Motor.OnWorld && PlaneTelemetry.Airborne){
                var pos=rig.transform.position;
                float limit=rig.Environment.fallKillDistance;
                if(pos.y<rig.Environment.FallKillPlane+1.6f || (limit>5 && pos.sqrMagnitude>(limit-2)*(limit-2))){
                    Notify(Rescue(Me,true)); return;
                }
            }
            if(!flying)return;
            if(flying!=rig || Me.IsSeated || PlayerBossGrabbed.Hangs(Me)){StopFlight(false);return;}
            bool input=!open && !UIState.BlocksGameplay && keys!=null;
            if(input && keys[Key.F7].wasPressedThisFrame){StopFlight(true);Notify("Flight off.");return;}
            var view=Quaternion.Euler(rig.Look.Pitch,rig.Look.Yaw,0);
            if(input){
                Vector2 move=GameInput.Move;
                float up=(keys[Key.Space].isPressed?1:0)-(keys[Key.LeftCtrl].isPressed?1:0);
                Vector3 dir=view*new Vector3(move.x,0,move.y)+Vector3.up*up;
                float rate=speed*(GameInput.SprintHeld?2.5f:1);
                rig.transform.position+=Vector3.ClampMagnitude(dir,1)*rate*Mathf.Min(Time.deltaTime,.06f);
            }
            if(cape)Beam(rig,view,input && keys[Key.L].wasPressedThisFrame);
        } catch(Exception e){Debug.LogError(e);ResetPowers();Notify("Powers reset. See Player.log.");}
    }
    void Beam(PlayerRig rig,Quaternion view,bool fire)
    {
        Vector3 aim=view*Vector3.forward;
        Vector3 origin=rig.Look.HeadPosition+aim*.45f;
        float now=Time.unscaledTime;
        if(fire && now>=nextLaser){
            beamTarget=origin+aim*90;
            nextLaser=now+.65f;beamUntil=now+.23f;
            if(Physics.Raycast(origin,aim,out RaycastHit hit,90,~0,QueryTriggerInteraction.Ignore)){
                beamTarget=hit.point;
                var hull=SysRefs.Hull;
                if(hull && (hit.collider.GetComponentInParent<HullPanel>() || hit.collider.GetComponentInParent<HullSystem>()))
                    hull.ServerDamageNear(hit.point,.25f);
                var state=GameState.Instance;
                if(state){
                    state.ServerBroadcastVfx("laser_impact",hit.point,Quaternion.LookRotation(hit.normal),1);
                    state.ServerBroadcastSfx("defib_zap",hit.point,.75f,1);
                }
            }
        }
        for(int i=0;i<2;i++){
            if(now>=beamUntil){if(beams[i])beams[i].enabled=false;continue;}
            if(!beams[i]){
                var boss=CapedBoss.Instance;
                if(!boss || !boss.beamMaterial)continue;
                var line=new GameObject("Host eye beam").AddComponent<LineRenderer>();
                beams[i]=line;
                line.sharedMaterial=boss.beamMaterial;
                line.positionCount=2;line.useWorldSpace=true;line.widthMultiplier=.035f;
                line.startColor=line.endColor=new Color(1,.15f,.08f);
            }
            beams[i].enabled=true;
            beams[i].SetPosition(0,origin+view*new Vector3(i==0?-.11f:.11f,-.08f,0));
            beams[i].SetPosition(1,beamTarget);
        }
    }
    void TypeAmount(char c)
    {
        if(c=='\b' && amount.Length>0)amount=amount.Substring(0,amount.Length-1);
        else if(c>='0' && c<='9' && amount.Length<10)amount+=c;
        else if(c=='\r'||c=='\n')searching=false;
        dirty=true;
    }
    string Credit()
    {
        var state=GameState.Instance;
        if(!state)return "No active game.";
        if(!int.TryParse(amount,out int n)||n<=0||(long)state.Money+n>2147483647L)return "Enter a positive amount within the balance limit.";
        int old=state.Money;
        state.ServerAddMoneyOldWay(n,"ledger.bonus");
        dirty=true;
        return $"Added {state.Money-old} to the shared balance. New balance: {state.Money}.";
    }
    void RefreshCrew(float now)
    {
        if(now<nextCrew)return;
        nextCrew=now+.4f;
        var state=GameState.Instance;
        string key=(state?state.Money.ToString():"")+" "+shield+" "+cape+" "+(flying!=null);
        foreach(var p in PlayerNet.All)if(p)key+=" / "+p.netId+" "+p.DisplayName+" "+p.IsDead+" "+p.IsSpectator;
        if(roster!=key){dirty=true;roster=key;}
    }
    void Crew()
    {
        var state=GameState.Instance;
        Box(26,98,554,564,Slate);
        Label(46,111,510,36,"SHARED BALANCE     "+(state?state.Money.ToString():"-"),21,Mint);
        Button(46,160,262,48,"",()=>{searching=true;amount="";dirty=true;});
        Label(58,160,242,48,amount+(searching?" |":""),23,White);
        Button(318,160,242,48,"Add money",()=>Run(Credit),Mint);
        Label(46,215,510,40,"Click the amount to replace it. Credits affect the crew.",17,Muted);
        Label(46,269,506,34,"HOST POWERS",19,Mint);
        Button(46,313,252,48,(ShieldReady?"Invincible":"Auto-revive")+(shield?"  ON":"  OFF"),()=>Run(()=>{
            SetShield(!shield);dirty=true;
            return shield?(ShieldReady?"Invincibility and fall rescue active.":"Auto-revive only. Inventory can drop."):"Protection off.";
        }),shield?Mint:Tile);
        Button(308,313,252,48,"Revive point   F10",()=>Run(()=>Rescue(Me,true)));
        Button(46,374,252,48,"Free flight"+(flying&&!cape?"  ON":""),()=>Run(()=>Fly(false)),flying&&!cape?Mint:Tile);
        Button(308,374,252,48,"Cape powers"+(cape?"  ON":""),()=>Run(()=>Fly(true)),cape?Amber:Tile);
        Button(46,437,68,42,"-",()=>{speed=Mathf.Max(2,speed-2);dirty=true;});
        Label(114,437,378,42,"Flight speed   "+speed+" m/s",20,White,true);
        Button(492,437,68,42,"+",()=>{speed=Mathf.Min(50,speed+2);dirty=true;});
        Label(46,488,518,80,"Move with WASD. Space climbs, Ctrl descends and Shift boosts. F7 stops flight. F10 returns you to the revive point.",18,Muted,false,true);
        Label(46,570,518,78,"Cape powers   /   L fires eye beams. A direct hit can damage the aircraft. Flight passes through walls.",18,Amber,false,true);
        var crew=new List<PlayerNet>();
        foreach(var p in PlayerNet.All)if(p)crew.Add(p);
        Label(606,98,266,48,"CREW   /   "+crew.Count,21,Mint);
        Pager(crew.Count,6,890,100);
        for(int i=0;i<6 && page*6+i<crew.Count;i++){
            var p=crew[page*6+i];
            int y=164+i*74;
            Box(606,y,548,66,Slate);
            Label(622,y+3,346,32,p.DisplayName+(p==Me?"  (you)":""),21);
            Label(622,y+33,346,27,p.IsSpectator?"Spectator":p.IsDead?"Deceased":"Alive",17,p.IsDead?Amber:Mint);
            if(p.IsDead&&!p.IsSpectator) Button(980,y+9,160,48,"Revive",()=>Run(()=>Rescue(p,false)),Mint);
        }
        Label(608,611,536,52,"Revival uses the defibrillator spawn rules. No item or charges required.",17,Muted,false,true);
    }
}
