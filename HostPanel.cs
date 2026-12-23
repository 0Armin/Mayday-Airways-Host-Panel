using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.SceneManagement;
using Mayday;
using Mayday.Systems;
using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Doorstop
{
    public static class Entrypoint
    {
        public static void Start()
        {
            SceneManager.sceneLoaded += Attach;
            try { LoadProtection(); }
            catch(Exception e) { startup=e.Message; }
        }

        static string startup="No optional protection module";
        static void LoadProtection()
        {
            // Doorstop runs before Unity loads gameplay. Only preload our local build for the exact matching game.
            const string original="MaydayAirways_Data/Managed/Assembly-CSharp.dll";
            const string guarded="HostPanel/shield/Assembly-CSharp.dll";
            if(!System.IO.File.Exists(guarded)) return;
            using(var sha=System.Security.Cryptography.SHA256.Create()){
                var hash=BitConverter.ToString(sha.ComputeHash(System.IO.File.ReadAllBytes(original))).Replace("-","");
                if(hash!="D4D78955C22C54AB4A48415966D4460399F25B70A6FC5D43882D08598ACD11D2"){
                    startup="Game version changed. Shield disabled.";return;
                }
            }
            startup=System.Reflection.Assembly.LoadFrom(System.IO.Path.GetFullPath(guarded)).Location;
        }

        static void Attach(Scene scene, LoadSceneMode mode)
        {
            if (panel) return;
            Debug.Log("[HostPanel] Attaching 0.4.1 / "+startup);
            var root = new GameObject("Mayday Host Panel");
            UnityEngine.Object.DontDestroyOnLoad(root);
            panel = root.AddComponent<HostPanel>();
        }

        static HostPanel panel;
    }
}
public sealed partial class HostPanel : MonoBehaviour
{
    readonly System.Random random = new System.Random();

    string[] events = Array.Empty<string>(), items = Array.Empty<string>();
    string filter = "", status = "";
    int tab;
    bool open;

    static bool Host => NetworkServer.active && NetworkClient.active &&
        PlayerNet.Local != null && PlayerNet.Local.isServer && PlayerNet.Local.isLocalPlayer;

    string notice;
    float noticeUntil;
    void Notify(string message)
    {
        notice = "Host Panel  |  " + message;
        noticeUntil = Time.realtimeSinceStartup + 5f;
        Debug.Log(notice);
    }

    void Start() { InitPowers(); Notify("Loaded. Press F6 while hosting."); }

    void Update()
    {
        TickPowers();
        if (open && (!Host || !UIState.InGameplay || !UIState.IsOpen(this))) Close();
        if (open) TickPanel();
        if (Keyboard.current == null || !Keyboard.current[Key.F6].wasPressedThisFrame) return;
        if (open) { Close(); return; }
        if (!Host) { Notify("Start a hosted session and enter the game."); return; }
        if (UIState.BlocksGameplay) { Notify("Close other menus and return to gameplay first."); return; }
        try {
            var ids = new List<string>();
            foreach (var source in Registry<IFailureSource>.Items)
                if (source != null && (!(source is UnityEngine.Object o) || o != null))
                    ids.AddRange(source.FailureIds ?? Array.Empty<string>());
            events = ids
                .Where(id => !string.IsNullOrEmpty(id)).Distinct().OrderBy(id => id).ToArray();
            items = ItemCatalog.All.Where(i => i != null && !string.IsNullOrEmpty(i.id)
                && NetPrefabs.ItemPrefab(i.id) != null).Select(i => i.id).Distinct().OrderBy(id => id).ToArray();
            status = "Live session. Changes can affect the whole crew.";
            open = true;
            UIState.Push(this);
            ShowPanel();
            Debug.Log($"Opened with {events.Length} failures and {items.Length} items.");
        } catch (Exception ex) { Close(); Debug.LogError(ex); Notify("Could not open. See Player.log."); }
    }

    void OnDisable() { ResetPowers(); Close(); }
    void Close()
    {
        if (!open) return;
        open = false;
        UIState.Pop(this);
        HidePanel();
    }

    void Run(Func<string> action)
    {
        if (!Host || !open) return;
        try { status = action(); }
        catch (Exception ex) { Debug.LogError(ex); status = "Action failed. Check Player.log."; }
    }

    string Trigger(string[] ids)
    {
        var director = SysRefs.Director;
        if (!director || ids.Length == 0) return "No failure director or events available.";
        return director.TriggerMatching(ids)
            ? (ids.Length == 1 ? "Triggered match for " + ids[0] : "Random failure triggered.")
            : "No eligible match in the current flight state.";
    }

    string Roll() => Roll((string[])events.Clone());

    string Roll(string[] ids)
    {

        for (int i = ids.Length - 1; i > 0; --i) {
            int j = random.Next(i + 1);
            (ids[i], ids[j]) = (ids[j], ids[i]);
        }
        return Trigger(ids);
    }

    string Give(string id)
    {
        var inv = PlayerNet.Local.Inventory;
        if (!inv || !NetPrefabs.ItemPrefab(id)) return "Inventory or item unavailable.";
        return inv.ServerGive(id, null) ? "Spawned " + id + ". Check inventory or floor." : "Couldn't spawn " + id;
    }

    void OnGUI()
    {
        if (!open && notice != null && Time.realtimeSinceStartup < noticeUntil)
            GUI.Box(new Rect(16, 16, 470, 36), notice);
    }
}
