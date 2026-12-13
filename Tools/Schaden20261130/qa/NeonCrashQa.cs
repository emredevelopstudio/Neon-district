// Pruefmodul fuer den Fahrzeugzustand im Windows-Player (nur Testkopie, -neon-crashqa).
// Ein Testkoerper mit VehicleDamageController fliegt weit ueber der Welt gegen eine Wand,
// gegen eine leichte Pylone und auf einen Boden; danach Reparatur an einem Schnellreisepunkt.
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using UnityEngine;

public static class NeonCrashQa
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static Assembly game;
    private static Type damageType;
    private static bool ok = true;

    public static void Run()
    {
        if (!Environment.GetCommandLineArgs().Contains("-neon-crashqa")) return;
        game = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "Assembly-CSharp");
        damageType = game.GetType("VehicleDamageController", true);
        var host = new GameObject("Neon crash QA");
        UnityEngine.Object.DontDestroyOnLoad(host);
        host.AddComponent<NeonCrashQaRunner>().StartCoroutine(Check());
    }

    private static object Get(object target, string name)
    {
        // Uebertragene Getter haben in der DLL keine Property-Metadaten, nur die get_-Methode.
        var p = damageType.GetProperty(name, All);
        if (p != null) return p.GetValue(target);
        return damageType.GetMethod("get_" + name, All).Invoke(target, null);
    }
    private static float Health(Component c) => (float)Get(c, "HealthFraction");

    private static void Expect(bool condition, string what)
    {
        if (!condition) ok = false;
        Debug.Log((condition ? "NEON CRASHQA ok: " : "NEON CRASHQA FEHLER: ") + what);
    }

    private static IEnumerator Shoot(Rigidbody car, Vector3 from, Vector3 velocity)
    {
        Time.timeScale = 1f;
        car.linearVelocity = Vector3.zero; car.angularVelocity = Vector3.zero;
        car.position = from; car.rotation = Quaternion.LookRotation(velocity.normalized == Vector3.down ? Vector3.forward : new Vector3(velocity.x, 0f, velocity.z).normalized);
        car.transform.SetPositionAndRotation(from, car.rotation);
        yield return new WaitForFixedUpdate();
        car.linearVelocity = velocity;
        // Treffer + Abstand > Zusammenfassungsfenster 0,5 s (Spielzeit, mit Echtzeit-Notbremse).
        float until = Time.time + 1f, stop = Time.realtimeSinceStartup + 10f;
        while (Time.time < until && Time.realtimeSinceStartup < stop) { Time.timeScale = 1f; yield return null; }
    }

    private static IEnumerator WaitGame(float seconds)
    {
        float until = Time.time + seconds, stop = Time.realtimeSinceStartup + 10f;
        while (Time.time < until && Time.realtimeSinceStartup < stop) { Time.timeScale = 1f; yield return null; }
    }

    private static IEnumerator Check()
    {
        // Warten, bis das Spiel geladen ist (Spielerauto mit Zustand vorhanden).
        float deadline = Time.realtimeSinceStartup + 300f;
        Component player = null;
        while (player == null && Time.realtimeSinceStartup < deadline)
        {
            player = UnityEngine.Object.FindAnyObjectByType(damageType) as Component;
            yield return null;
        }
        Expect(player != null, "Spielerauto mit VehicleDamageController gefunden" + (player ? " (" + player.name + ")" : ""));
        if (player != null) Expect(!(bool)Get(player, "isDestroyed"), "Spielerauto nicht zerstoert");
        // Erst nach dem Laden der Welt testen (Ladebildschirm haelt die Zeit an).
        var loading = game.GetType("NeonWorldLoading");
        var isLoading = loading != null ? loading.GetProperty("IsLoading", All) : null;
        while (isLoading != null && (bool)isLoading.GetValue(null) && Time.realtimeSinceStartup < deadline) yield return null;
        yield return new WaitForSecondsRealtime(3f);
        Time.timeScale = 1f;
        Debug.Log("NEON CRASHQA: Welt bereit nach " + Time.realtimeSinceStartup.ToString("F0") + " s, timeScale " + Time.timeScale + ", Physik " + Physics.simulationMode);

        Vector3 o = new Vector3(0f, 4000f, 0f);
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.name = "QA wall"; wall.transform.position = o + new Vector3(0f, 0f, 30f); wall.transform.localScale = new Vector3(30f, 20f, 2f);
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.name = "QA floor"; floor.transform.position = o + new Vector3(200f, -10f, 0f); floor.transform.localScale = new Vector3(40f, 2f, 40f);

        var carObject = new GameObject("QA crash car");
        carObject.transform.position = o;
        var box = carObject.AddComponent<BoxCollider>(); box.size = new Vector3(1.9f, 1.3f, 4.6f);
        var car = carObject.AddComponent<Rigidbody>();
        car.mass = 1500f; car.useGravity = false; car.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        car.interpolation = RigidbodyInterpolation.None;
        // Loser Frontstossfaenger wie beim F82/E92 (DetachablePart, haelt 80).
        var bumper = GameObject.CreatePrimitive(PrimitiveType.Cube);
        bumper.name = "QA bumper"; bumper.transform.SetParent(carObject.transform, false);
        bumper.transform.localPosition = new Vector3(0f, 0f, 2.15f); bumper.transform.localScale = new Vector3(1.8f, .4f, .3f);
        var partType = game.GetType("DetachablePart", true);
        var part = bumper.AddComponent(partType);
        var damage = carObject.AddComponent(damageType);
        Expect(damage != null && part != null, "AddComponent VehicleDamageController + DetachablePart");
        damageType.GetMethod("RefreshModules", All).Invoke(damage, null);
        yield return new WaitForFixedUpdate();
        Func<string, object> P = n => partType.GetProperty(n, All).GetValue(part);
        Func<bool> needs = () => (bool)Get(damage, "NeedsRepair");
        Func<string> state = () => "Teil " + ((float)P("CurrentPartHealth")).ToString("F1") + "/80, lose=" + P("IsDetached") +
            ", Reparatur noetig=" + needs() + ", Zustandswert=" + Health(damage) + ", zerstoert=" + Get(damage, "isDestroyed");
        Expect(!needs() && Mathf.Approximately(Health(damage), 1f), "Start unbeschaedigt");

        // 1. Leichte Pylone (5 kg) mit 50 km/h: kein Schaden.
        var cone = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cone.name = "QA cone"; cone.transform.position = o + new Vector3(-100f, 0f, 10f); cone.transform.localScale = new Vector3(.4f, .8f, .4f);
        var coneBody = cone.AddComponent<Rigidbody>(); coneBody.mass = 5f; coneBody.useGravity = false;
        yield return Shoot(car, o + new Vector3(-100f, 0f, 0f), new Vector3(0f, 0f, 50f / 3.6f));
        Debug.Log("NEON CRASHQA: Pylone 50 km/h -> " + state());
        Expect(!needs(), "Pylone hinterlaesst keinen Schaden");

        // 2. Wand mit 50 km/h: Stossfaenger angeschlagen, bleibt dran.
        yield return Shoot(car, o + new Vector3(0f, 0f, 15f), new Vector3(0f, 0f, 50f / 3.6f));
        Debug.Log("NEON CRASHQA: Wand 50 km/h -> " + state());
        Expect((bool)P("IsDamaged") && !(bool)P("IsDetached") && needs(), "50 km/h: Teil beschaedigt, haengt noch");

        // 3. Wand mit 120 km/h: Stossfaenger faellt nach wenigen harten Treffern ab; Auto nie zerstoert.
        int hits = 0;
        while (!(bool)P("IsDetached") && hits < 4)
        {
            hits++;
            yield return Shoot(car, o + new Vector3(0f, 0f, 15f), new Vector3(0f, 0f, 120f / 3.6f));
            Debug.Log("NEON CRASHQA: Wand 120 km/h #" + hits + " -> " + state());
        }
        Expect((bool)P("IsDetached") && hits <= 3, "Stossfaenger nach " + hits + " harten Treffern ab");
        Expect(!(bool)Get(damage, "isDestroyed") && Mathf.Approximately(Health(damage), 1f), "kein Zustandswert, nie zerstoert");

        // 4. Reparatur-Spot: zu schnell -> keine Reparatur, angehalten -> repariert.
        var travel = game.GetType("NeonFastTravelPoints", true);
        var points = (Array)travel.GetProperty("All", All).GetValue(null);
        object first = null;
        foreach (var p in points) if ((string)p.GetType().GetField("Id").GetValue(p) == "city_west") first = p;
        if (first == null) first = points.GetValue(0);
        Vector3 spot = (Vector3)first.GetType().GetField("Position").GetValue(first) + Vector3.up * 3f;
        Debug.Log("NEON CRASHQA: Spot " + first.GetType().GetField("Name").GetValue(first) + " bei " + spot);
        UnityEngine.Object.Destroy(wall); UnityEngine.Object.Destroy(floor); UnityEngine.Object.Destroy(cone);
        car.isKinematic = true;
        car.position = spot; carObject.transform.position = spot;
        car.isKinematic = false; car.detectCollisions = false;
        car.linearVelocity = new Vector3(20f, 0f, 0f);
        yield return WaitGame(.4f);
        Debug.Log("NEON CRASHQA: Spot mit 72 km/h -> " + state());
        Expect((bool)P("IsDetached") && needs(), "mit 72 km/h am Spot: nicht repariert");
        car.linearVelocity = Vector3.zero;
        car.position = spot; carObject.transform.position = spot;
        yield return WaitGame(.7f);
        Debug.Log("NEON CRASHQA: Spot angehalten -> " + state());
        Expect(!(bool)P("IsDetached") && !needs(), "angehalten am Spot: Stossfaenger wieder dran, alles repariert");

        UnityEngine.Object.Destroy(carObject);
        yield return null;
        Debug.Log(ok ? "NEON CRASHQA PASS" : "NEON CRASHQA FAIL");
        Application.Quit(ok ? 0 : 1);
    }
}

public sealed class NeonCrashQaRunner : MonoBehaviour { }
