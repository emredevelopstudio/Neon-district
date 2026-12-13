using UnityEngine;
using U = UnityEngine;

// Language hook: these global-namespace classes shadow UnityEngine.GUI/GUILayout for
// every script of this assembly (C# finds global types before `using` imports), so all
// on-screen IMGUI text passes NeonLanguage.T without touching ~300 call sites.
// internal: editor scripts (other assembly) keep the real UnityEngine.GUI.
// Text fields are user input and stay untranslated.
internal static class GUI
{
    public static Color color { get => U.GUI.color; set => U.GUI.color = value; }
    public static Color backgroundColor { get => U.GUI.backgroundColor; set => U.GUI.backgroundColor = value; }
    public static Color contentColor { get => U.GUI.contentColor; set => U.GUI.contentColor = value; }
    public static Matrix4x4 matrix { get => U.GUI.matrix; set => U.GUI.matrix = value; }
    public static bool enabled { get => U.GUI.enabled; set => U.GUI.enabled = value; }
    public static bool changed { get => U.GUI.changed; set => U.GUI.changed = value; }
    public static GUISkin skin { get => U.GUI.skin; set => U.GUI.skin = value; }
    public static int depth { get => U.GUI.depth; set => U.GUI.depth = value; }
    public static string tooltip { get => U.GUI.tooltip; set => U.GUI.tooltip = value; }

    private static string T(string s) => NeonLanguage.T(s);
    private static GUIContent T(GUIContent c) => NeonLanguage.T(c);

    public static void Label(Rect r, string t) => U.GUI.Label(r, T(t));
    public static void Label(Rect r, string t, GUIStyle s) => U.GUI.Label(r, T(t), s);
    public static void Label(Rect r, GUIContent c) => U.GUI.Label(r, T(c));
    public static void Label(Rect r, GUIContent c, GUIStyle s) => U.GUI.Label(r, T(c), s);
    public static void Label(Rect r, Texture i) => U.GUI.Label(r, i);
    public static void Label(Rect r, Texture i, GUIStyle s) => U.GUI.Label(r, i, s);

    public static bool Button(Rect r, string t) => U.GUI.Button(r, T(t));
    public static bool Button(Rect r, string t, GUIStyle s) => U.GUI.Button(r, T(t), s);
    public static bool Button(Rect r, GUIContent c) => U.GUI.Button(r, T(c));
    public static bool Button(Rect r, GUIContent c, GUIStyle s) => U.GUI.Button(r, T(c), s);
    public static bool Button(Rect r, Texture i) => U.GUI.Button(r, i);
    public static bool Button(Rect r, Texture i, GUIStyle s) => U.GUI.Button(r, i, s);

    public static void Box(Rect r, string t) => U.GUI.Box(r, T(t));
    public static void Box(Rect r, string t, GUIStyle s) => U.GUI.Box(r, T(t), s);
    public static void Box(Rect r, GUIContent c) => U.GUI.Box(r, T(c));
    public static void Box(Rect r, GUIContent c, GUIStyle s) => U.GUI.Box(r, T(c), s);
    public static void Box(Rect r, Texture i) => U.GUI.Box(r, i);
    public static void Box(Rect r, Texture i, GUIStyle s) => U.GUI.Box(r, i, s);

    public static bool Toggle(Rect r, bool v, string t) => U.GUI.Toggle(r, v, T(t));
    public static bool Toggle(Rect r, bool v, string t, GUIStyle s) => U.GUI.Toggle(r, v, T(t), s);
    public static bool Toggle(Rect r, bool v, GUIContent c) => U.GUI.Toggle(r, v, T(c));
    public static bool Toggle(Rect r, bool v, GUIContent c, GUIStyle s) => U.GUI.Toggle(r, v, T(c), s);

    public static Rect Window(int id, Rect r, U.GUI.WindowFunction f, string t) => U.GUI.Window(id, r, f, T(t));
    public static Rect Window(int id, Rect r, U.GUI.WindowFunction f, string t, GUIStyle s) => U.GUI.Window(id, r, f, T(t), s);
    public static Rect Window(int id, Rect r, U.GUI.WindowFunction f, GUIContent c) => U.GUI.Window(id, r, f, T(c));
    public static Rect Window(int id, Rect r, U.GUI.WindowFunction f, GUIContent c, GUIStyle s) => U.GUI.Window(id, r, f, T(c), s);
    public static void DragWindow() => U.GUI.DragWindow();
    public static void DragWindow(Rect r) => U.GUI.DragWindow(r);

    public static void BeginGroup(Rect r) => U.GUI.BeginGroup(r);
    public static void BeginGroup(Rect r, GUIStyle s) => U.GUI.BeginGroup(r, s);
    public static void BeginGroup(Rect r, string t, GUIStyle s) => U.GUI.BeginGroup(r, T(t), s);
    public static void EndGroup() => U.GUI.EndGroup();

    public static Vector2 BeginScrollView(Rect r, Vector2 p, Rect v) => U.GUI.BeginScrollView(r, p, v);
    public static Vector2 BeginScrollView(Rect r, Vector2 p, Rect v, bool h, bool vv) => U.GUI.BeginScrollView(r, p, v, h, vv);
    public static Vector2 BeginScrollView(Rect r, Vector2 p, Rect v, GUIStyle h, GUIStyle vv) => U.GUI.BeginScrollView(r, p, v, h, vv);
    public static Vector2 BeginScrollView(Rect r, Vector2 p, Rect v, bool h, bool vv, GUIStyle hs, GUIStyle vs) => U.GUI.BeginScrollView(r, p, v, h, vv, hs, vs);
    public static void EndScrollView() => U.GUI.EndScrollView();
    public static void EndScrollView(bool handle) => U.GUI.EndScrollView(handle);

    public static float HorizontalSlider(Rect r, float v, float a, float b) => U.GUI.HorizontalSlider(r, v, a, b);
    public static float HorizontalSlider(Rect r, float v, float a, float b, GUIStyle s, GUIStyle t) => U.GUI.HorizontalSlider(r, v, a, b, s, t);

    public static string TextField(Rect r, string t) => U.GUI.TextField(r, t);
    public static string TextField(Rect r, string t, int max) => U.GUI.TextField(r, t, max);
    public static string TextField(Rect r, string t, GUIStyle s) => U.GUI.TextField(r, t, s);
    public static string TextField(Rect r, string t, int max, GUIStyle s) => U.GUI.TextField(r, t, max, s);
    public static string PasswordField(Rect r, string t, char m) => U.GUI.PasswordField(r, t, m);
    public static string PasswordField(Rect r, string t, char m, int max) => U.GUI.PasswordField(r, t, m, max);
    public static string PasswordField(Rect r, string t, char m, GUIStyle s) => U.GUI.PasswordField(r, t, m, s);
    public static string PasswordField(Rect r, string t, char m, int max, GUIStyle s) => U.GUI.PasswordField(r, t, m, max, s);
    public static void SetNextControlName(string n) => U.GUI.SetNextControlName(n);
    public static string GetNameOfFocusedControl() => U.GUI.GetNameOfFocusedControl();
    public static void FocusControl(string n) => U.GUI.FocusControl(n);

    public static void DrawTexture(Rect r, Texture i) => U.GUI.DrawTexture(r, i);
    public static void DrawTexture(Rect r, Texture i, ScaleMode m) => U.GUI.DrawTexture(r, i, m);
    public static void DrawTexture(Rect r, Texture i, ScaleMode m, bool a) => U.GUI.DrawTexture(r, i, m, a);
    public static void DrawTexture(Rect r, Texture i, ScaleMode m, bool a, float asp) => U.GUI.DrawTexture(r, i, m, a, asp);
    public static void DrawTexture(Rect r, Texture i, ScaleMode m, bool a, float asp, Color c, float bw, float br) => U.GUI.DrawTexture(r, i, m, a, asp, c, bw, br);
    public static void DrawTexture(Rect r, Texture i, ScaleMode m, bool a, float asp, Color c, Vector4 bw, float br) => U.GUI.DrawTexture(r, i, m, a, asp, c, bw, br);
    public static void DrawTexture(Rect r, Texture i, ScaleMode m, bool a, float asp, Color c, Vector4 bw, Vector4 br) => U.GUI.DrawTexture(r, i, m, a, asp, c, bw, br);
    public static void DrawTextureWithTexCoords(Rect r, Texture i, Rect uv) => U.GUI.DrawTextureWithTexCoords(r, i, uv);
    public static void DrawTextureWithTexCoords(Rect r, Texture i, Rect uv, bool a) => U.GUI.DrawTextureWithTexCoords(r, i, uv, a);
}

internal static class GUILayout
{
    public static void Label(string t, params GUILayoutOption[] o) => U.GUILayout.Label(NeonLanguage.T(t), o);
    public static void Label(string t, GUIStyle s, params GUILayoutOption[] o) => U.GUILayout.Label(NeonLanguage.T(t), s, o);
    public static void Label(GUIContent c, params GUILayoutOption[] o) => U.GUILayout.Label(NeonLanguage.T(c), o);
    public static void Label(GUIContent c, GUIStyle s, params GUILayoutOption[] o) => U.GUILayout.Label(NeonLanguage.T(c), s, o);
    public static void BeginArea(Rect r) => U.GUILayout.BeginArea(r);
    public static void BeginArea(Rect r, GUIStyle s) => U.GUILayout.BeginArea(r, s);
    public static void EndArea() => U.GUILayout.EndArea();
}
