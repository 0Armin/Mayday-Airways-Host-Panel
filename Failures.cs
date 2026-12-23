using System;
using System.Collections.Generic;
using Mayday;
using Mayday.UI;
using UnityEngine;
using Model=Mayday.UI.PlaneStatusModel;
using Part=Mayday.UI.PlanePart;

public sealed partial class HostPanel
{
    int zone, opacity=95,menuScale=90;
    static readonly string[] Zones={"All", "Left engine", "Right engine","Cockpit","Fuel","Cabin","Doors","Galley","Lavatory","Hull","Gear","Weather","Encounters","Other"};
    static readonly Part[] Areas={Part.Count,Part.EngineL,Part.EngineR,Part.Cockpit,Part.TankL,Part.CabinMidL,Part.DoorMain,Part.Galley,Part.Lav,Part.Tail,Part.GearNose};
    static int Group(string id)
    {
        if(id.StartsWith("engine.")||id.StartsWith("cowl."))return id.EndsWith(".1")?2:1;
        if(id.StartsWith("fuel."))return 4;
        if(id.StartsWith("pax.")||id.StartsWith("cabin.")||id.StartsWith("bulb."))return 5;
        if(id.StartsWith("door."))return 6;
        if(id.StartsWith("galley.")||id.StartsWith("kitchen."))return 7;
        if(id.StartsWith("lav."))return 8;
        if(id.StartsWith("hull.")||id.StartsWith("wing."))return 9;
        if(id.Contains("gear")||id.Contains("wheel")||id.Contains("tyre"))return 10;
        if(id.Contains("pirate")||id.Contains("boss")||id.Contains("traffic")||id.Contains("caped"))return 12;
        if(id.StartsWith("weather.")||id.StartsWith("world."))return 11;
        if(id.StartsWith("ap.")||id.StartsWith("elec.")||id.StartsWith("flight."))return 3;
        return 13;
    }
    static string EventName(string id)
    {
        int g=Group(id);
        if((g==1||g==2||g==4) && (id.EndsWith(".0")||id.EndsWith(".1")))
            id=(id.EndsWith(".0")?"Left ":"Right ")+id.Substring(0,id.Length-2);
        return Pretty(id).Replace("pax ","Passenger ").Replace("elec ","Electrical ").Replace("ap ","Autopilot ")
            .Replace("hatchl","left hatch").Replace("hatchr","right hatch").Replace("world ","").Replace("lav ","Lavatory ");
    }
    void Pick(int i)
    {
        zone=i; filter=""; page=0; dirty=true;
    }
    void Failures()
    {
        Model.Want(6);Model.Update(Time.unscaledTime);
        var counts=new int[Zones.Length];
        var choices=new List<string>();
        foreach(var id in events){
            int g=Group(id);
            counts[0]++;counts[g]++;
            if((zone==0||zone==g) && (id+" "+EventName(id)+" "+Zones[g]).IndexOf(filter,StringComparison.OrdinalIgnoreCase)>=0) choices.Add(id);
        }
        Box(26,98,582,564,Slate);
        Label(42,105,542,36,"SELECT A SYSTEM",18,Mint);
        map=BlueprintView.Build(panel,"Failure map",StatusInk.BpTab,BlueprintView.Show.Interior|BlueprintView.Show.GearAlways|BlueprintView.Show.Grid);
        map.SetFrame(new Rect(38,150,558,316));map.Tick(Time.unscaledTime);
        if(zone>0 && zone<Areas.Length)map.Ring(Areas[zone],0);
        // Use the nearest real tablet anchor for clicks between the labeled controls.
        for(int z=1;z<Areas.Length;z++){
            Vector2 a=map.AnchorPx(Areas[z]);
            if(a.x<188 || a.x>446 || a.y<152 || a.y>463)continue;
            Box(a.x-4,a.y-4,8,8,zone==z?Amber:Mint);
        }
        int[] left={3,1,4,6,9},right={10,2,5,7,8};
        for(int i=0;i<5;i++){
            void Tag(int z,int x){
                Button(x,158+60*i,149,44,Zones[z],()=>Pick(z),zone==z?Mint:Tile,counts[z]+" events");
            }
            Tag(left[i],38);Tag(right[i],447);
        }
        int[] misc={0,11,12,13};
        for(int i=0;i<4;i++){
            int z=misc[i];
            Button(38+i*141,477,135,44,Zones[z],()=>Pick(z),zone==z?Mint:Tile);
        }
        Button(38,539,269,48,"Random in group",()=>Run(()=>{
            var pool=choices.ToArray();
            if(pool.Length==0)return "No matches.";
            return Roll(pool);
        }),Tile);
        Button(318,539,278,48,"Random from all",()=>Run(Roll),Amber);
        Label(44,594,544,58,"Click the plane or a system to filter. Only Trigger and random picks start events.",18,Muted,false,true);
        Label(630,96,254,48,Zones[zone]+"   /   "+choices.Count,22,White);
        Pager(choices.Count,6,890,99);
        Button(630,154,426,46,"",()=>{searching=true;dirty=true;},Slate);
        Label(645,154,398,46,filter==""&&!searching?"Search this group":filter+(searching?" |":""),19,searching?Mint:White);
        Button(1066,154,88,46,"Clear",()=>{filter="";page=0;dirty=true;});
        if(choices.Count==0) Label(634,262,510,84,"No events here. Select All or clear the search.",20,Muted,true,true);
        for(int i=0;i<6 && page*6+i<choices.Count;i++){
            string id=choices[page*6+i];
            int y=214+i*75;
            int g=Group(id);
            Button(630,y,396,66,"",()=>Pick(g),Slate,id);
            Label(644,y+4,370,23,Zones[g].ToUpperInvariant(),15,Mint);
            Label(644,y+25,370,37,EventName(id),20);
            Button(1034,y,120,66,"Trigger",()=>Run(()=>Trigger(new[]{id})),Amber,id);
        }
    }
    void PickAnchor(Vector2 pos)
    {
        if(pos.x<188 || pos.x>446 || pos.y<150 || pos.y>466)return;
        int best=0;
        float distance=55*55;
        for(int z=1;z<Areas.Length;z++){
            float d=(pos-map.AnchorPx(Areas[z])).sqrMagnitude;
            if(d<distance){distance=d;best=z;}
        }
        float right=(pos-map.AnchorPx(Part.TankR)).sqrMagnitude;
        if(right<distance)best=4;
        if(best!=0)Pick(best);
    }
    void PanelSettings()
    {
        void Setting(int x,string name,int current,int min,Action<int> change){
            Button(x,692,36,38,"-",()=>change(Mathf.Max(min,current-5)));
            Label(x+36,692,139,38,name+" "+current+"%",17,White,true);
            Button(x+175,692,36,38,"+",()=>change(Mathf.Min(100,current+5)));
        }
        Setting(711,"Opacity",opacity,40,v=>{opacity=v;dirty=true;PlayerPrefs.SetInt("MaydayPanel.Opacity",v);});
        Setting(943,"Size",menuScale,65,v=>{menuScale=v;dirty=true;PlayerPrefs.SetInt("MaydayPanel.Size",v);});
    }
}
