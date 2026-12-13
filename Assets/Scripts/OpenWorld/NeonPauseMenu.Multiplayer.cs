using UnityEngine;
using UnityEngine.Networking;
using Auth = NeonFirebaseAuth;

public sealed partial class NeonPauseMenu
{
    private const string EmailField = "multiplayer.email";
    private const string NameField = "multiplayer.name";
    private const string PasswordField = "multiplayer.password";
    private const string ConfirmField = "multiplayer.confirm";
    private static readonly string[] LoginFields = { NameField, PasswordField };
    private static readonly string[] RegistrationFields = { NameField, PasswordField, ConfirmField };

    private Auth.Mode multiplayerMode;
    private Auth.Session multiplayerSession;
    private UnityWebRequest multiplayerRequest;
    private string multiplayerKey, multiplayerMessage, multiplayerFocus;
    private string multiplayerEmail = "", multiplayerName = "", multiplayerPassword = "", multiplayerConfirmation = "";
    private bool multiplayerError, multiplayerNameClaiming;
    private GUIStyle multiplayerInputStyle, multiplayerMessageStyle;

    private void OpenMultiplayer()
    {
        ResetMultiplayer();
        multiplayerKey = Auth.LoadApiKey();
        SelectMultiplayerMode(Auth.Mode.Login);
        garagePage = GaragePage.Multiplayer;
    }

    private void LeaveMultiplayer()
    {
        ResetMultiplayer();
        garagePage = GaragePage.Home;
    }

    private void ResetMultiplayer()
    {
        if (multiplayerRequest != null)
        {
            multiplayerRequest.Abort();
            multiplayerRequest.Dispose();
            multiplayerRequest = null;
        }
        multiplayerNameClaiming = false;
        multiplayerSession = null;
        multiplayerKey = multiplayerMessage = multiplayerFocus = null;
        multiplayerEmail = multiplayerName = multiplayerPassword = multiplayerConfirmation = "";
    }

    private void SelectMultiplayerMode(Auth.Mode mode)
    {
        multiplayerMode = mode;
        multiplayerMessage = null;
        multiplayerPassword = multiplayerConfirmation = "";
        multiplayerFocus = NameField;
    }

    private void SubmitMultiplayer()
    {
        if (multiplayerRequest != null || multiplayerSession != null || joiningVilla) return;

        string email = multiplayerEmail.Trim();
        string name = multiplayerName.Trim();
        if (!System.Text.RegularExpressions.Regex.IsMatch(name, "^[A-Za-z0-9_]{3,24}$"))
        { MultiplayerStatus("Nutzername: 3–24 Zeichen, Buchstaben, Zahlen und Unterstrich.", true); return; }
        if (multiplayerPassword.Length == 0)
        { MultiplayerStatus("Gib dein Passwort ein.", true); return; }
        if (multiplayerMode == Auth.Mode.Register)
        {
            if (!NeonRaceLeaderboard.ValidName(name))
            { MultiplayerStatus("Gib einen gültigen Fahrernamen ein (bis zu 24 Zeichen).", true); return; }
            if (multiplayerPassword.Length < 6)
            { MultiplayerStatus("Wähle ein Passwort mit mindestens 6 Zeichen.", true); return; }
            if (multiplayerPassword != multiplayerConfirmation)
            { MultiplayerStatus("Die Passwörter stimmen nicht überein.", true); return; }
        }
        if (string.IsNullOrEmpty(multiplayerKey))
        { MultiplayerStatus("Firebase ist noch nicht eingerichtet. Konten sind nach der Verbindung verfügbar.", true); return; }

        multiplayerRequest = Auth.CreateRequest(multiplayerMode, multiplayerKey, email, multiplayerPassword, name);
        if (multiplayerRequest == null) { MultiplayerStatus("Nutzerkonto-Backend ist noch nicht freigeschaltet.",true); return; }
        multiplayerPassword = multiplayerConfirmation = "";
        multiplayerMessage = null;
        multiplayerRequest.SendWebRequest();
    }

    private void PollMultiplayerRequest()
    {
        if (multiplayerRequest == null || !multiplayerRequest.isDone) return;
        using var request = multiplayerRequest;
        multiplayerRequest = null;
        string error = request.result == UnityWebRequest.Result.Success ? null : Auth.ReadError(request, multiplayerMode);
        if (error != null)
        {
            multiplayerNameClaiming=false;
            MultiplayerStatus(error, true);
            multiplayerFocus = multiplayerMode == Auth.Mode.ResetPassword ? EmailField : PasswordField;
            return;
        }
        var candidate = Auth.ReadSession(request);
        if (candidate == null)
        {
            MultiplayerStatus("Firebase hat keine gültige Anmeldung bestätigt. Bitte versuche es erneut.", true);
            multiplayerFocus = PasswordField;
            return;
        }
        if (string.IsNullOrEmpty(Auth.LoadRankedUrl()) && !multiplayerNameClaiming)
        {
            multiplayerNameClaiming=true;
            multiplayerRequest=Auth.ClaimUsername(multiplayerKey,candidate,multiplayerName.Trim());
            multiplayerRequest.SendWebRequest();return;
        }
        multiplayerNameClaiming=false;multiplayerSession=candidate;
        if (string.IsNullOrEmpty(multiplayerSession.displayName))
            multiplayerSession.displayName = multiplayerName.Trim();
        ConnectToVilla();
    }

    private void MultiplayerStatus(string message, bool error = false)
    {
        multiplayerMessage = message;
        multiplayerError = error;
    }

    private void DrawMultiplayer(float width)
    {
        NeonGarageMenuTheme.Label(new Rect(58, 114, 300, 24), "O N L I N E", NeonGarageMenuTheme.Small, NeonGarageMenuTheme.Accent);
        NeonGarageMenuTheme.Label(new Rect(58, 145, 350, 55), "Multiplayer", NeonGarageMenuTheme.Heading);
        if (!joiningVilla && NeonGarageMenuTheme.Button(new Rect(width - 238, 145, 180, 50), "‹  Zurück"))
        { LeaveMultiplayer(); return; }

        Rect panel = new Rect(58, 220, Mathf.Min(570, width - 116), 588);
        NeonGarageMenuTheme.Fill(panel, NeonGarageMenuTheme.Paper);
        float x = panel.x + 32;
        float contentWidth = panel.width - 64;
        multiplayerMessageStyle ??= new GUIStyle(NeonGarageMenuTheme.Body)
        { fontSize = 17, wordWrap = true, alignment = TextAnchor.UpperLeft };

        if (multiplayerSession != null)
        {
            string name = multiplayerSession.displayName;
            NeonGarageMenuTheme.Label(new Rect(x, 250, contentWidth, 55), "Villa Stadtblick", NeonGarageMenuTheme.Heading);
            if (!string.IsNullOrEmpty(name))
                NeonGarageMenuTheme.Label(new Rect(x, 319, contentWidth, 38), "Nutzername · " + name);
            NeonGarageMenuTheme.Label(new Rect(x, 371, contentWidth, 58), multiplayerMessage, multiplayerMessageStyle,
                multiplayerError ? new Color(1f, .69f, .66f) : NeonGarageMenuTheme.Accent);
            if (joiningVilla) return;
            if (NeonGarageMenuTheme.Button(new Rect(x, 448, contentWidth, 50), "Erneut verbinden", true))
                ConnectToVilla();
            if (NeonGarageMenuTheme.Button(new Rect(x, 508, contentWidth, 46), "Abmelden"))
            {
                ResetMultiplayer();
                multiplayerKey = Auth.LoadApiKey();
                SelectMultiplayerMode(Auth.Mode.Login);
            }
            NeonGarageMenuTheme.Label(new Rect(58, 837, contentWidth, 28), "ESC  Zurück", NeonGarageMenuTheme.Small);
            return;
        }

        bool previousEnabled = GUI.enabled;
        bool busy = multiplayerRequest != null;
        GUI.enabled = previousEnabled && !busy;
        bool register = multiplayerMode == Auth.Mode.Register;
        bool reset = multiplayerMode == Auth.Mode.ResetPassword;
        HandleMultiplayerFormKeys(register, reset, busy);
        float half = (contentWidth - 10) * .5f;
        if (NeonGarageMenuTheme.Button(new Rect(x, 250, half, 45), "Anmelden", false, !register && !reset) && multiplayerMode != Auth.Mode.Login)
            SelectMultiplayerMode(Auth.Mode.Login);
        if (NeonGarageMenuTheme.Button(new Rect(x + half + 10, 250, half, 45), "Konto erstellen", false, register) && !register)
            SelectMultiplayerMode(Auth.Mode.Register);

        float y = 317;
        multiplayerName = DrawMultiplayerInput(x, y, contentWidth, "Nutzername", NameField, multiplayerName, 24);
        multiplayerPassword = DrawMultiplayerInput(x, y + 76, contentWidth, "Passwort", PasswordField, multiplayerPassword, 4096, true);
        if (register)
            multiplayerConfirmation = DrawMultiplayerInput(x, y + 152, contentWidth, "Passwort wiederholen", ConfirmField, multiplayerConfirmation, 4096, true);
        else if (reset)
            multiplayerEmail = DrawMultiplayerInput(x, y + 152, contentWidth, "Bisherige E-Mail (nur Kontoverknüpfung)", EmailField, multiplayerEmail, 255);
        string submit = reset ? "Bestehendes Konto verbinden" : register ? "Konto erstellen" : "Anmelden";
        if (NeonGarageMenuTheme.Button(new Rect(x, 632, contentWidth, 54), busy ? "Wird verarbeitet …" : submit, true))
            SubmitMultiplayer();
        if (!register && !reset && NeonGarageMenuTheme.Button(new Rect(x, 695, contentWidth, 36), "Bestehendes Konto verbinden"))
            SelectMultiplayerMode(Auth.Mode.ResetPassword);
        GUI.enabled = previousEnabled;

        string message = multiplayerMessage;
        if (!busy && message == null && string.IsNullOrEmpty(multiplayerKey)) message = "Firebase ist noch nicht verbunden.";
        if (message != null)
            NeonGarageMenuTheme.Label(new Rect(x, 744, contentWidth, 51), message, multiplayerMessageStyle,
                multiplayerMessage == null ? NeonGarageMenuTheme.Muted : multiplayerError ? new Color(1f, .69f, .66f) : NeonGarageMenuTheme.Accent);
        NeonGarageMenuTheme.Label(new Rect(58, 837, panel.width, 28), "TAB  Eingabefeld wechseln    ENTER  Bestätigen    ESC  Zurück", NeonGarageMenuTheme.Small);

        if (multiplayerFocus != null && Event.current.type == EventType.Repaint)
        {
            GUI.FocusControl(multiplayerFocus);
            multiplayerFocus = null;
        }
    }

    private void HandleMultiplayerFormKeys(bool register, bool reset, bool busy)
    {
        Event evt = Event.current;
        if (busy || multiplayerFocus != null || evt.type != EventType.KeyDown) return;
        if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
        {
            evt.Use();
            SubmitMultiplayer();
        }
        else if (evt.keyCode == KeyCode.Tab)
        {
            string next = NameField;
            if (true)
            {
                string[] fields = reset ? new[] { NameField, PasswordField, EmailField } : register ? RegistrationFields : LoginFields;
                int index = System.Array.IndexOf(fields, GUI.GetNameOfFocusedControl());
                int step = evt.shift ? fields.Length - 1 : 1;
                next = index < 0 ? fields[0] : fields[(index + step) % fields.Length];
            }
            GUI.FocusControl(next);
            evt.Use();
        }
    }

    private string DrawMultiplayerInput(float x, float y, float width, string label, string id, string value, int limit, bool secret = false)
    {
        multiplayerInputStyle ??= new GUIStyle(GUI.skin.textField)
        { font = NeonGarageMenuTheme.Body.font, fontSize = 20, padding = new RectOffset(12, 12, 0, 0), alignment = TextAnchor.MiddleLeft };
        NeonGarageMenuTheme.Label(new Rect(x, y, width, 23), label, NeonGarageMenuTheme.Small);
        Rect rect = new Rect(x, y + 25, width, 42);
        GUI.SetNextControlName(id);
        return secret
            ? GUI.PasswordField(rect, value, '•', limit, multiplayerInputStyle)
            : GUI.TextField(rect, value, limit, multiplayerInputStyle);
    }
}
