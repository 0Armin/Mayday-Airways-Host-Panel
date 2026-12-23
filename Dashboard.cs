using System;
using System.Collections.Generic;
using Mayday;
using Mayday.UI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Model = Mayday.UI.PlaneStatusModel;

public sealed partial class HostPanel
{
    const int W = 1180, H = 740;
    const int Navy=0x0B1524, Slate=0x14283C, Tile=0x203951, White=0xF5FAFF,
        Muted=0xB9CCDF, Mint=0x63E7CA, Amber=0xFFC26A, Red=0xFF897E, Hover=0x345975;
    static Color Ink(int v) => new Color32((byte)(v>>16),(byte)(v>>8),(byte)v,255);
    RectTransform canvasRoot, panel;
    UIText footer;
    BlueprintView map;
    Keyboard keyboard;
    int page, pages;
    float nextScan;
    bool dirty, searching;
    float showResultUntil;
    readonly string[] tabs = { "Aircraft", "Events", "Items", "Controls", "Crew" };
    sealed class Hit
    {
        public Rect bounds;
        public Image image;
        public Color normal;
        public Action click;
        public string tip;
    }
    readonly List<Hit> hits = new List<Hit>();
    static void Place(RectTransform t,float x,float y,float w,float h)
    {
        t.anchorMin=t.anchorMax=t.pivot=new Vector2(0,1);
        t.anchoredPosition=new Vector2(x,-y);
        t.sizeDelta=new Vector2(w,h);
    }
    Image Box(float x,float y,float w,float h,int color,Sprite icon=null)
    {
        var b=UIF.Image(panel,"Surface",icon,Ink(color),false);
        Place(b.rectTransform,x,y,w,h);
        return b;
    }
    UIText Label(float x,float y,float w,float h,string s,int size=20,int color=White,bool center=false,bool wrap=false)
    {
        var t=UIF.Text(panel,"Label",s,size,Ink(color),center?TextAlignmentOptions.Center:TextAlignmentOptions.Left,false,wrap);
        t.Tmp.overflowMode=TextOverflowModes.Ellipsis;
        Place(t.Rect,x,y,w,h);
        return t;
    }
    Image Button(float x,float y,float w,float h,string s,Action click,int bg=Tile,string tip=null)
    {
        var b=Box(x,y,w,h,bg);
        if(click!=null) hits.Add(new Hit{bounds=new Rect(x,y,w,h),image=b,normal=b.color,click=click,tip=tip});
        if(s.Length>0) Label(x+4,y,w-8,h,s,20,bg==Mint||bg==Amber||bg==Red?Navy:click==null?Muted:White,true);
        return b;
    }
    void ShowPanel()
    {
        canvasRoot=UIF.Rect("Host panel overlay",null);
        var canvas=canvasRoot.gameObject.AddComponent<Canvas>();
        canvas.renderMode=RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder=32000;
        keyboard=Keyboard.current;
        if(keyboard!=null) keyboard.onTextInput+=Typed;
        ResetPage();
        Render();
    }
    void HidePanel()
    {
        if(keyboard!=null) keyboard.onTextInput-=Typed;
        keyboard=null;
        pending=null;
        if(canvasRoot) {canvasRoot.gameObject.SetActive(false);Destroy(canvasRoot.gameObject);}
        canvasRoot=panel=null;
        map=null;
        hits.Clear();
        jobs.Clear();
    }
    void ResetPage()
    {
        zone=0; filter=""; searching=false; page=0; dirty=true; nextScan=0; armedUntil=0;
    }
    void Typed(char c)
    {
        if(!open || !searching) return;
        if(tab==4){TypeAmount(c);return;}
        if(tab!=1 && tab!=2)return;
        if(c=='\b' && filter.Length>0) filter=filter.Substring(0,filter.Length-1);
        else if(c=='\r' || c=='\n') searching=false;
        else if(filter.Length<30 && (char.IsLetterOrDigit(c)||" ._-".IndexOf(c)>=0)) filter+=c;
        else return;
        page=0; dirty=true;
    }
    void TickPanel()
    {
        try {
            if(!canvasRoot) {Close();return;}
            float now=Time.unscaledTime;
            if(tab==0) {
                Model.Update(now);
                if(armedUntil>0 && now>=armedUntil){armedUntil=0; dirty=true;}
                if(now>=nextScan) { nextScan=now+0.5f; Model.Want(6); Scan(); }
            }
            if(tab==1){Model.Update(now); if(now>=nextScan){Model.Want(6);nextScan=now+1;}}
            if(tab==4) RefreshCrew(now);
            if(dirty) Render();
            float k=menuScale*.01f*Mathf.Min((Screen.width-22f)/W,(Screen.height-22f)/H);
            panel.localScale=new Vector3(k,k,1);
            if(map!=null) {
                map.Tick(now);
                if(tab==0) flightState.Text=Model.Airborne?"IN FLIGHT":"ON GROUND";
                if(tab==0) telemetry.Text=$"Hull   {Model.HullIntegrity*100:0}%       Fuel L   {Model.Tank(0)*100:0}%       Fuel R   {Model.Tank(1)*100:0}%";
            }
            var mouse=Mouse.current;
            if(mouse==null) return;
            Vector2 pos=mouse.position.ReadValue();
            pos=new Vector2((pos.x-Screen.width*.5f)/k+W*.5f,(Screen.height*.5f-pos.y)/k+H*.5f);
            Hit active=null;
            foreach(var b in hits) if(b.bounds.Contains(pos)) active=b;
            foreach(var b in hits) b.image.color=b!=active?b.normal:b.normal==Ink(Mint)?Ink(0x99F8E3):
                b.normal==Ink(Amber)||b.normal==Ink(Red)?Ink(0xFFDEAD):Ink(Hover);
            float wheel=mouse.scroll.ReadValue().y;
            if(wheel!=0 && pages>1) ChangePage(wheel>0?-1:1);
            if(mouse.leftButton.wasPressedThisFrame) {
                if(searching) {searching=false;dirty=true;}
                if(active!=null && Host) { active.click(); showResultUntil=now+2; }
                else if(tab==1 && map!=null)PickAnchor(pos);
            }
            if(open) footer.Text=now<showResultUntil?status:active?.tip??status;
        } catch(Exception e) {Debug.LogError(e);Close();Notify("Panel error. See Player.log.");}
    }
    void Render()
    {
        if(panel) {panel.gameObject.SetActive(false);Destroy(panel.gameObject);}
        map=null; hits.Clear(); pages=1;
        panel=UIF.Rect("Host dashboard",canvasRoot);
        panel.anchorMin=panel.anchorMax=panel.pivot=new Vector2(.5f,.5f);
        panel.anchoredPosition=Vector2.zero; panel.sizeDelta=new Vector2(W,H);
        float scale=menuScale*.01f*Mathf.Min((Screen.width-22f)/W,(Screen.height-22f)/H);
        panel.localScale=new Vector3(scale,scale,1);
        panel.gameObject.AddComponent<CanvasGroup>().alpha=opacity*.01f;
        Box(0,0,W,H,Navy);
        Box(0,0,W,4,Mint);
        Label(26,16,190,46,"HOST   /   PANEL",26,Mint);
        for(int i=0;i<tabs.Length;i++){
            int t=i;
            Button(223+155*i,16,146,46,tabs[i],()=>{tab=t;ResetPage();},tab==i?Mint:Slate);
        }
        Button(1010,16,144,46,"Close   F6",Close);
        Box(0,76,W,2,Tile);
        if(tab==0) Aircraft();
        else if(tab==3) Controls();
        else if(tab==1) Failures();
        else if(tab==4) Crew();
        else Catalog();
        Box(0,682,W,58,Slate);
        PanelSettings();
        footer=Label(26,686,670,46,status,19,White,false,true);
        Debug.Log($"[HostPanel] {tabs[tab]} page {page+1}/{pages} | {jobs.Count} issues");
        dirty=false;
    }
    void ChangePage(int delta)
    {
        int n=Mathf.Clamp(page+delta,0,pages-1);
        if(page!=n){page=n;dirty=true;}
    }
    void Pager(int count,int size,int x,int y)
    {
        pages=Mathf.Max(1,(count+size-1)/size);
        page=Mathf.Clamp(page,0,pages-1);
        Button(x,y,82,42,"Prev",page>0?(Action)(()=>ChangePage(-1)):null,page>0?Tile:Slate);
        Label(x+84,y,96,42,$"{page+1} / {pages}",19,White,true);
        Button(x+182,y,82,42,"Next",page+1<pages?(Action)(()=>ChangePage(1)):null,page+1<pages?Tile:Slate);
    }
    static string Pretty(string id) => id.Replace('_',' ').Replace('.',' ').Replace('-',' ');
    void Catalog()
    {

        Button(26,98,440,48,"",()=>{searching=true;dirty=true;},Slate);
        Box(26,144,440,2,searching?Mint:Muted);
        Label(40,98,412,46,filter.Length==0&&!searching?"Search by name or ID":filter+(searching?" |":""),20,searching?Mint:White);
        Button(476,98,82,48,"Clear",ResetPage);
        var list=new List<string>();
        foreach(string id in items) {
            var info=ItemCatalog.Get(id);
            string terms=id+" "+Pretty(id)+(info==null?"":" "+info.DisplayName+" "+info.category);
            if(terms.IndexOf(filter,StringComparison.OrdinalIgnoreCase)>=0) list.Add(id);
        }
        Label(583,98,286,48,list.Count+" items   /   Give one",20,Mint);

        Pager(list.Count,18,890,100);
        if(list.Count==0) Label(26,300,1128,80,"No matches. Try a shorter search.",24,Muted,true);
        for(int i=0;i<18 && page*18+i<list.Count;i++){
            string id=list[page*18+i];

                int x=26+i%6*190,y=166+i/6*170;
                var info=ItemCatalog.Get(id);
                string name=info.DisplayName;
                if(string.IsNullOrEmpty(name)) name=Pretty(id);
                Button(x,y,178,158,"",()=>Run(()=>Give(id)),Tile,$"{name}   /   {info.category}   /   {id}");
                Sprite icon=ItemIcons.Get(id);
                if(icon) Box(x+45,y+9,88,88,White,icon).preserveAspect=true;
                else Label(x,y+12,178,80,ItemIcons.Initials(id),29,Mint,true);
                Label(x+5,y+99,168,54,name,19,White,true,true);
        }
    }
}
