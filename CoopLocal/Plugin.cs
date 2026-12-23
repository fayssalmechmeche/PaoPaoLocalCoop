using System;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace CoopLocal;

// Mod entry point. Depending on this process's role (see Role):
//  - normal launch: only adds the "Local co-op" menu entry, which opens the two co-op windows (see Launcher).
//    Solo and online co-op are not affected;
//  - co-op window: window 1 on the left, window 2 on the right; each player picks "Local co-op" in the menu,
//    or (automatic start) window 1 hosts and window 2 joins on its own;
//  - relay: reads the controllers for both windows, without a window of its own.
[BepInPlugin("local.paopao.cooplocal", "CoopLocal", Version)]
public class Plugin : BasePlugin
{
    public const string Version = "0.4.0";
    public static Plugin Instance;

    public override void Load()
    {
        Instance = this;
        Role.Detect();
        Settings.Load(Config);
        if (Role.IsRelay) { Relay.Run(); return; }

        Log.LogInfo($"CoopLocal {Version} loaded. " + (Role.Active
            ? $"Window {Role.Window}, {(Role.AutoStart ? "automatic start (" + Role.Current + ")" : "menu selection")}"
            : "Normal launch: \"Local co-op\" is in the main menu."));

        if (Role.Active)
        {
            Launcher.WindowOpened();
            FocusPatch.Apply();
        }
        else Taskbar.RestoreIfLeftHidden();
        LocalMenu.Apply();
        ClassInjector.RegisterTypeInIl2Cpp<Runner>();
        var go = new GameObject("CoopLocalRunner");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideAndDontSave;
        go.AddComponent<Runner>();
    }
}

// Unity component that runs the mod every frame.
// It only contains Update(): all the logic is in static classes.
public class Runner : MonoBehaviour
{
    public Runner(IntPtr ptr) : base(ptr) { }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        Launcher.Tick(dt);
        LocalMenu.Tick(dt);
        if (!Role.Active) return;
        Session.Tick(dt);
        InputAssign.Tick(dt);
        XInputFeed.Hook();
        WindowLayout.Tick(dt);
        ProcessPriority.Tick(dt);
    }
}
