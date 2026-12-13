using System;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

internal static class NeonFirebaseAuth
{
    internal enum Mode { Login, Register, ResetPassword }

    [Serializable] private sealed class Config { public string apiKey = "", databaseUrl = "", rankedUrl = ""; }
    [Serializable] private sealed class ErrorBody { public ErrorDetail error; }
    [Serializable] private sealed class ErrorDetail { public string message; }

    [Serializable] private class PasswordRequest
    {
        public string email, password;
        public bool returnSecureToken = true;
    }

    [Serializable] private sealed class RegistrationRequest : PasswordRequest
    {
        public string displayName;
    }

    [Serializable] private sealed class ResetRequest
    {
        public string email;
        public string requestType = "PASSWORD_RESET";
    }

    [Serializable] internal sealed class Session
    {
        public string localId, idToken, displayName, refreshToken, expiresIn;
        internal double RefreshAt { get; set; }
    }

    [Serializable] private sealed class RefreshedSession { public string user_id, id_token, refresh_token, expires_in; }

    internal static string LoadApiKey()
    {
        if (UsingEmulator) return "demo-neon-district";
        return LoadConfig()?.apiKey?.Trim();
    }

    internal static string LoadDatabaseUrl()
    {
        if (UsingEmulator) return "http://127.0.0.1:9000";
        string value = LoadConfig()?.databaseUrl?.Trim();
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            !uri.IsDefaultPort || uri.PathAndQuery != "/" || uri.UserInfo.Length != 0 || uri.Fragment.Length != 0)
            return null;
        return uri.Host.EndsWith(".firebasedatabase.app", StringComparison.OrdinalIgnoreCase) ||
               uri.Host.EndsWith(".firebaseio.com", StringComparison.OrdinalIgnoreCase) ? uri.GetLeftPart(UriPartial.Authority) : null;
    }

    private static Config LoadConfig()
    {
        try
        {
            string path = Path.Combine(Application.streamingAssetsPath, "NeonFirebaseAuth.json");
            return ReadJson<Config>(File.ReadAllText(path));
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    internal static bool UsingEmulator => Environment.GetEnvironmentVariable("NEON_FIREBASE_AUTH_EMULATOR") == "1" &&
        (Application.isEditor || Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-ranked-qa")>=0);

    [Serializable] private sealed class AccountRequest
    {
        public string action, username, password, legacyEmail;
    }
    internal static string LoadRankedUrl()
    {
        if(UsingEmulator)return "http://127.0.0.1:8081/";
        string value=LoadConfig()?.rankedUrl?.Trim();
        if (!Uri.TryCreate(value,UriKind.Absolute,out var uri) || uri.Scheme != "https" ||
            uri.UserInfo.Length>0 || !uri.IsDefaultPort) return null;
        return value.TrimEnd('/');
    }
    internal static UnityWebRequest CreateRequest(Mode mode, string key, string email, string password, string name)
    {
        string endpoint=LoadRankedUrl();
        if(string.IsNullOrEmpty(endpoint))
        {
            string action=mode==Mode.Register?"signUp":"signInWithPassword";
            string alias=UsernameAlias(name);
            string directBody=JsonUtility.ToJson(new RegistrationRequest{email=mode==Mode.ResetPassword?email:alias,password=password,displayName=name});
            var direct=UnityWebRequest.Post("https://identitytoolkit.googleapis.com/v1/accounts:"+action+"?key="+Uri.EscapeDataString(key),directBody,"application/json");
            direct.timeout=30;direct.redirectLimit=0;return direct;
        }
        string body=JsonUtility.ToJson(new AccountRequest { action=mode==Mode.Register?"register":mode==Mode.ResetPassword?"migrate":"login",username=name,password=password,legacyEmail=email });
        var request=UnityWebRequest.Post(endpoint,body,"application/json");
        request.timeout=90;request.redirectLimit=0;return request;
    }

    internal static string UsernameAlias(string name)
    {
        using var hash=System.Security.Cryptography.SHA256.Create();
        byte[] bytes=hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(name.Trim().ToLowerInvariant()));
        return "u_"+BitConverter.ToString(bytes).Replace("-","").ToLowerInvariant()+"@users.neondistrict.invalid";
    }
    [Serializable] private sealed class ClaimRequest { public string idToken,email,displayName; public bool returnSecureToken=true; }
    internal static UnityWebRequest ClaimUsername(string key,Session session,string name)
    {
        string body=JsonUtility.ToJson(new ClaimRequest{idToken=session.idToken,email=UsernameAlias(name),displayName=name});
        var request=UnityWebRequest.Post("https://identitytoolkit.googleapis.com/v1/accounts:update?key="+Uri.EscapeDataString(key),body,"application/json");
        request.timeout=30;request.redirectLimit=0;return request;
    }

    internal static Session ReadSession(UnityWebRequest request)
    {
        var session = ReadJson<Session>(request.downloadHandler.text);
        if (session == null || string.IsNullOrEmpty(session.localId) || string.IsNullOrEmpty(session.idToken)) return null;
        SetRefreshTime(session, session.expiresIn);
        return session;
    }

    internal static UnityWebRequest RefreshRequest(string key, Session session)
    {
        const string host = "securetoken.googleapis.com";
        string url = "https://" + host;
        if (UsingEmulator) url = "http://127.0.0.1:9099/" + host;
        var request = UnityWebRequest.Post(url + "/v1/token?key=" + Uri.EscapeDataString(key),
            "grant_type=refresh_token&refresh_token=" + Uri.EscapeDataString(session.refreshToken),
            "application/x-www-form-urlencoded");
        request.timeout = 8;
        request.redirectLimit = 0;
        return request;
    }

    internal static bool ApplyRefresh(UnityWebRequest request, Session session)
    {
        if (request.result != UnityWebRequest.Result.Success) return false;
        var refreshed = ReadJson<RefreshedSession>(request.downloadHandler.text);
        if (refreshed == null || refreshed.user_id != session.localId ||
            string.IsNullOrEmpty(refreshed.id_token) || string.IsNullOrEmpty(refreshed.refresh_token)) return false;
        session.idToken = refreshed.id_token;
        session.refreshToken = refreshed.refresh_token;
        SetRefreshTime(session, refreshed.expires_in);
        return true;
    }

    private static void SetRefreshTime(Session session, string expiresIn)
    {
        int lifetime = int.TryParse(expiresIn, out int seconds) && seconds > 0 ? seconds : 3600;
        session.RefreshAt = Time.realtimeSinceStartupAsDouble + Math.Max(1, lifetime - 60);
    }

    internal static string ReadError(UnityWebRequest request, Mode mode)
    {
        if (request.result == UnityWebRequest.Result.ConnectionError)
            return "Firebase ist gerade nicht erreichbar. Prüfe deine Internetverbindung.";
        if (request.responseCode == 429)
            return "Zu viele Versuche. Warte kurz und versuche es erneut.";

        string code = ReadJson<ErrorBody>(request.downloadHandler.text)?.error?.message;
        if (!string.IsNullOrEmpty(code) && code.Length < 240 && !code.Contains("_") && !code.Contains("<")) return code;
        if (code != null)
        {
            int separator = code.IndexOf(':');
            if (separator >= 0) code = code.Substring(0, separator).Trim();
        }
        switch (code)
        {
            case "EMAIL_NOT_FOUND":
            case "INVALID_PASSWORD":
            case "INVALID_LOGIN_CREDENTIALS": return "Nutzername oder Passwort ist falsch.";
            case "EMAIL_EXISTS": return "Dieser Nutzername ist bereits vergeben.";
            case "INVALID_EMAIL": return "Prüfe die bisherigen Zugangsdaten des Kontos.";
            case "WEAK_PASSWORD":
            case "PASSWORD_DOES_NOT_MEET_REQUIREMENTS": return "Das Passwort erfüllt die Anforderungen von Firebase nicht.";
            case "USER_DISABLED": return "Dieses Konto ist gesperrt.";
            case "TOO_MANY_ATTEMPTS_TRY_LATER": return "Zu viele Versuche. Warte kurz und versuche es erneut.";
            case "OPERATION_NOT_ALLOWED":
            case "PASSWORD_LOGIN_DISABLED":
            case "API_KEY_INVALID":
            case "PROJECT_NOT_FOUND":
            case "CONFIGURATION_NOT_FOUND": return "Firebase Authentication ist für dieses Spiel noch nicht eingerichtet.";
            default: return "Die Anfrage ist fehlgeschlagen. Bitte versuche es erneut.";
        }
    }

    private static T ReadJson<T>(string json) where T : class
    {
        try { return JsonUtility.FromJson<T>(json); }
        catch (ArgumentException) { return null; }
    }
}
