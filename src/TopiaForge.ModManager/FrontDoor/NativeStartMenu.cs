using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TopiaForge.ModManager.Core;

namespace TopiaForge.ModManager
{
    /// <summary>
    /// Robotopia's own start menu: the app its main menu runs (<c>StartMenuApp</c> in <c>StartMenu.dll</c>), the actions
    /// behind its buttons, and the guard on the three that start Robotopia's own modes. Every symbol is resolved by name and
    /// declared in the manager's game bindings, never compiled against, so a build that renames one leaves that part off and
    /// says so in the log instead of failing the game.
    /// <para>
    /// The guard asks the front door's coordinator about every start, however it was reached: a click, a key, a
    /// controller, or a press that leaked past a TopiaForge surface. Only a start the coordinator approved (an allowance,
    /// used once) or one it answers yes to runs.
    /// </para>
    /// </summary>
    internal sealed class NativeStartMenu : IDisposable
    {
        internal const string AppTypeName = "StartMenuApp, StartMenu";
        private const string HarmonyId = "io.github.furroxide.topiaforge.modmanager.start-menu";
        private static NativeStartMenu? active;

        private readonly Harmony harmony;
        private readonly Func<NativeModeEntry, bool> shouldRun;
        private readonly Action<string> warn;
        private readonly Action screenClosed;
        private readonly bool allowOnFailure;
        private readonly Dictionary<NativeModeEntry, MethodInfo> starts = new Dictionary<NativeModeEntry, MethodInfo>();
        private MethodInfo? openSettings;
        private MethodInfo? openAudioSetup;
        private MethodInfo? quit;
        private object? app;
        private NativeModeEntry? allowance;

        private NativeStartMenu(Func<NativeModeEntry, bool> shouldRun, Action<string> warn, Action screenClosed, bool allowOnFailure)
        {
            this.shouldRun = shouldRun;
            this.warn = warn;
            this.screenClosed = screenClosed;
            this.allowOnFailure = allowOnFailure;
            harmony = new Harmony(HarmonyId);
        }

        /// <summary>The guard covers all three of Robotopia's own modes.</summary>
        internal bool GuardsEveryMode { get; private set; }

        /// <summary>How many of Robotopia's three own modes the guard covers on this build.</summary>
        internal int GuardedCount => starts.Count;

        /// <summary>The guard covers <paramref name="entry"/>, so the front door can start it and the game's button asks first.</summary>
        internal bool Guards(NativeModeEntry entry) => starts.ContainsKey(entry);

        /// <summary>The game's start menu is mounted, so its actions can run.</summary>
        internal bool IsMounted => app != null;

        /// <summary>
        /// Settings, Audio and level select are Robotopia's own screens. The front door steps aside for one only when the
        /// game says it closed again, so a build without that signal keeps the front door rather than losing it.
        /// </summary>
        internal bool CanOpenSettings => openSettings != null && app != null && ScreensReportClosing;
        internal bool CanOpenAudioSetup => openAudioSetup != null && app != null && ScreensReportClosing;

        /// <summary>The game reports going back from each of its own screens to its menu.</summary>
        internal bool ScreensReportClosing { get; private set; }

        /// <summary>
        /// Installs the guard and the mount tracking. Returns null when the start menu is not this build's, after saying
        /// what is missing; the front door then offers none of Robotopia's own modes. <paramref name="allowOnFailure"/> is
        /// what a start gets when the coordinator itself fails: true only for a profile that loaded no packages.
        /// </summary>
        internal static NativeStartMenu? TryInstall(Func<NativeModeEntry, bool> shouldRun, Action<string> warn, Action screenClosed,
            bool allowOnFailure)
        {
            if (active != null) throw new InvalidOperationException("The start-menu guard is already installed.");
            var menu = new NativeStartMenu(shouldRun ?? throw new ArgumentNullException(nameof(shouldRun)),
                warn ?? throw new ArgumentNullException(nameof(warn)),
                screenClosed ?? throw new ArgumentNullException(nameof(screenClosed)), allowOnFailure);
            var type = Type.GetType(AppTypeName, throwOnError: false);
            if (type == null)
            {
                warn("Robotopia's start menu (" + AppTypeName + ") was not found on this build. The front door cannot start "
                    + "Robotopia's own modes, Settings or Audio, and the game's own buttons are not guarded.");
                return null;
            }

            active = menu;
            try
            {
                menu.Install(type);
                return menu;
            }
            catch (Exception error)
            {
                warn("The start-menu guard could not be installed: " + error.Message);
                menu.Dispose();
                return null;
            }
        }

        /// <summary>
        /// Starts one of Robotopia's own modes the coordinator has already approved. The allowance covers this call only, so
        /// a second press arriving meanwhile is still asked about.
        /// </summary>
        internal bool Start(NativeModeEntry entry)
        {
            if (app == null || !starts.TryGetValue(entry, out var method)) return false;
            allowance = entry;
            try
            {
                method.Invoke(app, null);
                return true;
            }
            catch (TargetInvocationException error)
            {
                warn("Robotopia's " + entry + " failed: " + (error.InnerException?.Message ?? error.Message));
                return false;
            }
            finally
            {
                allowance = null;
            }
        }

        internal bool OpenSettings() => Invoke(openSettings, app, "Settings");

        internal bool OpenAudioSetup() => Invoke(openAudioSetup, app, "Audio setup");

        /// <summary>Quits as the game's own Quit button does, or returns false when that is unavailable.</summary>
        internal bool Quit() => Invoke(quit, null, "Quit");

        public void Dispose()
        {
            try
            {
                harmony.UnpatchSelf();
            }
            catch (Exception error)
            {
                warn("The start-menu guard could not be removed cleanly: " + error.Message);
            }

            app = null;
            if (ReferenceEquals(active, this)) active = null;
        }

        private void Install(Type type)
        {
            const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
            Patch(type, "RishUI.IMountingListener.ElementDidMount", instance, postfix: nameof(Mounted));
            Patch(type, "RishUI.IMountingListener.ElementWillUnmount", instance, postfix: nameof(Unmounted));
            var guarded = 0;
            guarded += Guard(type, "StartDemo", NativeModeEntry.StartDemo, nameof(StartDemoPrefix));
            guarded += Guard(type, "LoadLastSave", NativeModeEntry.LoadLastSave, nameof(LoadLastSavePrefix));
            guarded += Guard(type, "GoToLevelSelect", NativeModeEntry.LevelSelect, nameof(LevelSelectPrefix));
            GuardsEveryMode = guarded == 3;
            openSettings = Find(type, "OpenSettings", instance);
            openAudioSetup = Find(type, "OpenAudioSetup", instance);
            quit = Find(type, "Quit", BindingFlags.Static | BindingFlags.NonPublic);
            var closing = 0;
            closing += Patch(type, "CloseSettings", BindingFlags.Static | BindingFlags.NonPublic, postfix: nameof(ScreenClosed)) == null ? 0 : 1;
            closing += Patch(type, "CloseAudioSetup", instance, postfix: nameof(ScreenClosed)) == null ? 0 : 1;
            closing += Patch(type, "GoToMainMenu", instance, postfix: nameof(ScreenClosed)) == null ? 0 : 1;
            ScreensReportClosing = closing == 3;
        }

        private int Guard(Type type, string name, NativeModeEntry entry, string prefix)
        {
            var method = Patch(type, name, BindingFlags.Instance | BindingFlags.NonPublic, prefix: prefix);
            if (method == null) return 0;
            starts[entry] = method;
            return 1;
        }

        private MethodInfo? Patch(Type type, string name, BindingFlags flags, string? prefix = null, string? postfix = null)
        {
            var method = Find(type, name, flags);
            if (method == null) return null;
            harmony.Patch(method,
                prefix: prefix == null ? null : new HarmonyMethod(typeof(NativeStartMenu).GetMethod(prefix, BindingFlags.NonPublic | BindingFlags.Static)),
                postfix: postfix == null ? null : new HarmonyMethod(typeof(NativeStartMenu).GetMethod(postfix, BindingFlags.NonPublic | BindingFlags.Static)));
            return method;
        }

        private MethodInfo? Find(Type type, string name, BindingFlags flags)
        {
            var method = type.GetMethod(name, flags, null, Type.EmptyTypes, null);
            if (method == null || method.ReturnType != typeof(void))
            {
                warn("Robotopia's start menu has no " + name + "() on this build; that part of the front door stays off.");
                return null;
            }

            return method;
        }

        private bool Invoke(MethodInfo? method, object? target, string what)
        {
            if (method == null || (!method.IsStatic && target == null)) return false;
            try
            {
                method.Invoke(method.IsStatic ? null : target, null);
                return true;
            }
            catch (TargetInvocationException error)
            {
                warn("Robotopia's " + what + " failed: " + (error.InnerException?.Message ?? error.Message));
                return false;
            }
        }

        private static void Mounted(object __instance)
        {
            if (active != null) active.app = __instance;
        }

        private static void Unmounted(object __instance)
        {
            if (active != null && ReferenceEquals(active.app, __instance)) active.app = null;
        }

        private static void ScreenClosed()
        {
            var self = active;
            if (self == null) return;
            try
            {
                self.screenClosed();
            }
            catch (Exception error)
            {
                self.warn("The front door could not return after a game screen closed: " + error.Message);
            }
        }

        private static bool StartDemoPrefix() => Allows(NativeModeEntry.StartDemo);

        private static bool LoadLastSavePrefix() => Allows(NativeModeEntry.LoadLastSave);

        private static bool LevelSelectPrefix() => Allows(NativeModeEntry.LevelSelect);

        /// <summary>True lets the game's own method run; false means the coordinator refused it or asks first.</summary>
        private static bool Allows(NativeModeEntry entry)
        {
            var self = active;
            if (self == null) return true;
            if (self.allowance == entry)
            {
                self.allowance = null;
                return true;
            }

            try
            {
                return self.shouldRun(entry);
            }
            catch (Exception error)
            {
                // An exception must not escape into the game's menu handler. A profile with mods fails closed: an unchecked
                // start could load the real save with them. A profile without packages has nothing to guard.
                self.warn("The start-menu guard failed and " + (self.allowOnFailure ? "let " : "refused ") + entry + ": "
                    + error.Message);
                return self.allowOnFailure;
            }
        }
    }
}
