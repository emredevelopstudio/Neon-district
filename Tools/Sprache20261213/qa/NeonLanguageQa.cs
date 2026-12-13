// Pruefmodul Sprache 13.12.2026: Englisch im echten Build. Nur fuer Testkopien mit umbenanntem Produkt
// (eigener Spielstand, eigene Registry), eingehaengt ueber ScriptingAssemblies.json + RuntimeInitializeOnLoads.json
// (siehe ../pruefen.sh). Englisch wird hier gesetzt (kein -neon-lang: jede -neon-Option sperrt "neues Spiel");
// NEON_LANG_CAPTURE=<datei>: nicht uebersetzte Texte landen in der Datei.
// NEON_LANGQA=<ordner>: Hauptmenue (EN, umgeschaltet DE, zurueck EN), Einstellungen, Spielstand, neues Spiel,
// Haendler, Kauf, Ziel-Anzeige, Pause, Handy, Weltkarte. Fotos von allem.
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

public static class NeonLanguageQa
{
    public const string IsolatedProduct = "NeonSpracheQaTest";
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.FlattenHierarchy;
    private static Assembly game;
    private static string photos;
    private static int shots;
    private static bool done;
    private static Type T(string name) => game.GetType(name, true);
    private static object Get(Type t, string member, object target = null)
    {
        var p = t.GetProperty(member, All);
        return p != null ? p.GetValue(target) : t.GetField(member, All).GetValue(target);
    }
    private static void Set(object o, string field, object value) => o.GetType().GetField(field, All).SetValue(o, value);
    private static object Call(Type t, string method, params object[] args) =>
        t.GetMethods(All).First(m => m.Name == method && m.GetParameters().Length == args.Length).Invoke(null, args);
    private static object Invoke(object o, string method, params object[] args) =>
        o.GetType().GetMethods(All).First(m => m.Name == method && m.GetParameters().Length == args.Length).Invoke(o, args);
    private static UnityEngine.Object Find(string type) => UnityEngine.Object.FindAnyObjectByType(T(type));
    // CaptureScreenshot speichert am Ende des Bildes: danach erst weitermachen, sonst zeigt das Foto schon den naechsten Schritt.
    private static IEnumerator Shot(string name)
    {
        ScreenCapture.CaptureScreenshot(Path.Combine(photos, (++shots).ToString("00") + "-" + name + ".png"));
        yield return null; yield return null;
    }

    public static void Guard()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NEON_LANGQA"))) return;
        if (!Application.persistentDataPath.Replace('\\', '/').EndsWith("/" + IsolatedProduct, StringComparison.Ordinal))
        { Debug.LogError("NEON LANGQA FAIL: kein Testprofil " + Application.persistentDataPath); Application.Quit(3); return; }
        var language = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "Assembly-CSharp").GetType("NeonLanguage", true);
        var english = language.GetProperty("English");
        english.GetValue(null);
        english.SetValue(null, true);
        language.GetField("capturePath", All).SetValue(null, Environment.GetEnvironmentVariable("NEON_LANG_CAPTURE"));
    }

    public static void Run()
    {
        photos = Environment.GetEnvironmentVariable("NEON_LANGQA");
        if (string.IsNullOrEmpty(photos)) return;
        game = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "Assembly-CSharp");
        Application.runInBackground = true;
        Directory.CreateDirectory(photos);
        var host = new GameObject("Neon language QA");
        UnityEngine.Object.DontDestroyOnLoad(host);
        host.AddComponent<NeonLanguageQaRunner>().StartCoroutine(Flow());
    }

    private static IEnumerator Wait(Func<bool> condition, float seconds, string what)
    {
        float deadline = Time.realtimeSinceStartup + seconds;
        while (!condition())
        {
            if (Time.realtimeSinceStartup > deadline)
            {
                yield return Shot("x-zeitueberschreitung");
                yield return new WaitForSecondsRealtime(1f);
                done = true;
                Debug.Log("NEON LANGQA FAIL: Zeitueberschreitung " + what);
                Application.Quit(1);
                yield break;
            }
            yield return null;
        }
        Debug.Log("NEON LANGQA: " + what + " nach " + Time.realtimeSinceStartup.ToString("F0") + " s");
    }

    private static IEnumerator Flow()
    {
        var language = T("NeonLanguage");
        Debug.Log("NEON LANGQA: Englisch=" + Get(language, "English") + " Test=" + Call(language, "T", "Spiel starten"));
        var menuType = T("NeonPauseMenu");
        Func<UnityEngine.Object> menu = () => Find("NeonPauseMenu");
        Func<bool> mainMenu = () => menu() != null && (bool)Get(menuType, "MainMenuOpen", menu()) && !(bool)Get(T("NeonWorldLoading"), "IsLoading");
        yield return Wait(mainMenu, 400f, "Hauptmenue offen");
        if (done) yield break;
        yield return new WaitForSecondsRealtime(3f);
        yield return Shot("hauptmenue-en");
        var items = ((string[])Get(menuType, "MainItems")).ToList();
        int lang = items.IndexOf("Sprache");
        Debug.Log("NEON LANGQA: Menuepunkte " + string.Join(", ", items) + " · Sprache an " + lang);
        menuType.GetMethod("Activate", All).Invoke(menu(), new object[] { lang });
        yield return new WaitForSecondsRealtime(1f);
        Debug.Log("NEON LANGQA: nach Umschalten Englisch=" + Get(language, "English"));
        yield return Shot("hauptmenue-de");
        menuType.GetMethod("Activate", All).Invoke(menu(), new object[] { lang });
        yield return new WaitForSecondsRealtime(1f);
        Debug.Log("NEON LANGQA: zurueck Englisch=" + Get(language, "English"));

        menuType.GetMethod("Activate", All).Invoke(menu(), new object[] { items.IndexOf("Einstellungen") });
        yield return new WaitForSecondsRealtime(2f);
        yield return Shot("einstellungen");
        Set(menu(), "settingsOpen", false);
        yield return new WaitForSecondsRealtime(.5f);
        menuType.GetMethod("Activate", All).Invoke(menu(), new object[] { items.IndexOf("Spiel neu starten") });
        yield return new WaitForSecondsRealtime(1f);
        yield return Shot("neu-starten-dialog");
        Set(menu(), "garagePage", Enum.ToObject(menuType.GetNestedType("GaragePage", All), 0));
        yield return new WaitForSecondsRealtime(1f);
        Invoke(menu(), "RefreshSavePreview");
        Set(menu(), "garagePage", Enum.ToObject(menuType.GetNestedType("GaragePage", All), 1));
        yield return new WaitForSecondsRealtime(1f);
        yield return Shot("spielstand");

        menuType.GetMethod("LoadGarageSave", All).Invoke(menu(), null);
        Func<bool> playing = () => (bool)Get(T("NeonSaveSystem"), "SessionRunning") && !(bool)Get(T("NeonWorldLoading"), "IsLoading") &&
            Find("PrototypeCarController") != null;
        yield return Wait(playing, 600f, "Spiel geladen");
        if (done) yield break;
        var previewType = T("NeonCityPreview");
        if ((bool)Get(previewType, "Running"))
        {
            yield return new WaitForSecondsRealtime(6f);
            yield return Shot("vorschau");
            Invoke(Find("NeonCityPreview"), "BeginEnding", false);
            yield return Wait(() => !(bool)Get(previewType, "Running") && !(bool)Get(T("NeonWorldLoading"), "IsLoading"), 300f, "Vorschau uebersprungen");
            if (done) yield break;
        }
        yield return new WaitForSecondsRealtime(5f);
        yield return Shot("haendler");
        yield return new WaitForSecondsRealtime(6f);
        yield return Shot("haendler-2");

        var save = Find("NeonSaveSystem");
        var collection = Find("GarageVehicleCollection");
        int savings = (int)Get(collection.GetType(), "Credits", collection);
        var offers = ((IEnumerable)Call(T("NeonUsedCarMarket"), "At", "westbogen")).Cast<object>().OrderBy(o => (int)o.GetType().GetField("price", All).GetValue(o)).ToList();
        var offer = offers.First(o => (int)o.GetType().GetField("price", All).GetValue(o) <= savings);
        var quoteType = T("NeonVehicleTrade").GetNestedType("Quote", All);
        var quote = Activator.CreateInstance(quoteType, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
            new object[] { false, (string)offer.GetType().GetField("model", All).GetValue(offer), null, (string)Get(offer.GetType(), "Id", offer) }, null);
        Debug.Log("NEON LANGQA: Kauf " + Invoke(save, "Purchase", quote));
        yield return new WaitForSecondsRealtime(6f);
        yield return Shot("nach-kauf");
        yield return new WaitForSecondsRealtime(8f);
        yield return Shot("ziel-anzeige");

        var pause = menu();
        Invoke(pause, "Pause");
        yield return new WaitForSecondsRealtime(1.5f);
        yield return Shot("pause");
        Invoke(pause, "OpenPhone");
        yield return new WaitForSecondsRealtime(1.5f);
        yield return Shot("handy");
        Invoke(pause, "Resume");
        yield return new WaitForSecondsRealtime(1.5f);
        var map = Find("NeonWorldMap");
        Invoke(map, "OpenMap");
        yield return new WaitForSecondsRealtime(4f);
        yield return Shot("weltkarte");
        yield return new WaitForSecondsRealtime(1f);
        Debug.Log("NEON LANGQA PASS: Fotos " + shots);
        Application.Quit(0);
    }
}

public sealed class NeonLanguageQaRunner : MonoBehaviour { }
