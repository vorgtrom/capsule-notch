using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Capsule
{
    // What Higgsfield's MCP server keeps for one sign-in: the tokens, and the client Capsule registered itself as. Saved
    // encrypted (SecretStore), as one block. Never logged or shown.
    public sealed class HiggsfieldToken
    {
        public string AccessToken = "", RefreshToken = "", ClientId = "", ClientSecret = "";
        public long ExpiresAtMs;

        public string ToJson()
        {
            var d = new Dictionary<string, object>();
            d["access"] = AccessToken;
            d["refresh"] = RefreshToken;
            d["client_id"] = ClientId;
            d["client_secret"] = ClientSecret;
            d["expires_at"] = ExpiresAtMs;
            return Json.Write(d);
        }

        public static HiggsfieldToken FromJson(string text)
        {
            object root = Json.TryParse(text);
            if (Json.Obj(root) == null) return null;
            var t = new HiggsfieldToken();
            t.AccessToken = Json.Str(Json.Get(root, "access")) ?? "";
            t.RefreshToken = Json.Str(Json.Get(root, "refresh")) ?? "";
            t.ClientId = Json.Str(Json.Get(root, "client_id")) ?? "";
            t.ClientSecret = Json.Str(Json.Get(root, "client_secret")) ?? "";
            t.ExpiresAtMs = (long)(Json.Num(Json.Get(root, "expires_at")) ?? 0);
            return t.ClientId == "" || (t.AccessToken == "" && t.RefreshToken == "") ? null : t;
        }

        public const string Purpose = "Capsule Higgsfield sign-in";
        public static HiggsfieldToken Load(string path) { return FromJson(SecretStore.Load(path, Purpose)); }
        // Signing in or out, and a renewal ending meanwhile, take turns with the file.
        internal static readonly object FileGate = new object();
        public static bool Delete(string path) { lock (FileGate) return SecretStore.Delete(path); }
        public static bool Save(string path, HiggsfieldToken t) { lock (FileGate) return SecretStore.Save(path, t.ToJson(), Purpose, "higgsfield"); }
    }

    // The sign-in with Higgsfield's MCP server (OAuth 2.1: the client registers itself, PKCE, a loopback redirect). The
    // endpoints are the ones its metadata at /.well-known/oauth-authorization-server names. Tests point Base at a fake.
    public sealed class HiggsfieldAuth
    {
        public const string McpUrl = "https://mcp.higgsfield.ai/mcp";
        public const string Scopes = "openid email offline_access";
        public const int TimeoutMs = 15000;
        public const int SignInTimeoutMs = 5 * 60 * 1000;

        public string Base = "https://mcp.higgsfield.ai";
        public string Resource = McpUrl;
        public Action<string> OpenBrowser = delegate(string url) { using (Process.Start(url)) { } };
        public Func<string, string, HttpResult> PostForm;   // set by tests: (url, form body)
        public Func<string, string, HttpResult> PostJson;   // set by tests: (url, json body)

        readonly object gate = new object();
        LoopbackCallback waiting;

        public void Cancel()
        {
            lock (gate) if (waiting != null) waiting.Cancel();
        }

        // The whole flow. Null when it didn't work, with problem saying why, in a line for the settings.
        public HiggsfieldToken SignIn(int timeoutMs, long now, out string problem)
        {
            problem = "";
            try
            {
                Pkce pkce = Pkce.Make();
                string state = GoogleOAuth.RandomUrlSafe(16);
                var listener = new LoopbackCallback();
                listener.DoneMessage = "Capsule is signed in to Higgsfield. You can close this tab.";
                lock (gate) waiting = listener;
                string redirect = listener.RedirectUri;
                CallbackResult callback;
                string clientId = "", clientSecret = "";
                try
                {
                    if (!Register(redirect, out clientId, out clientSecret))
                    {
                        problem = "Higgsfield didn't accept Capsule's sign-in";
                        return null;
                    }
                    try { OpenBrowser(AuthUrl(clientId, redirect, pkce.Challenge, state)); }
                    catch (Exception) { problem = "Couldn't open the browser"; return null; }
                    callback = listener.Wait(state, timeoutMs);
                }
                finally
                {
                    listener.Dispose();
                    lock (gate) waiting = null;
                }
                if (callback.Cancelled) return null;
                if (callback.TimedOut) { problem = "Sign-in wasn't finished in time. Try again."; return null; }
                if (callback.Error != null)
                {
                    problem = callback.Error == "access_denied" ? "Sign-in was cancelled in the browser" : "Higgsfield refused the sign-in (" + callback.Error + ")";
                    return null;
                }
                TokenResult token = ParseToken(Post(Base + "/oauth2/token", new List<KeyValuePair<string, string>>
                {
                    GoogleOAuth.Field("grant_type", "authorization_code"),
                    GoogleOAuth.Field("code", callback.Code),
                    GoogleOAuth.Field("redirect_uri", redirect),
                    GoogleOAuth.Field("client_id", clientId),
                    GoogleOAuth.Field("client_secret", clientSecret),
                    GoogleOAuth.Field("code_verifier", pkce.Verifier),
                    GoogleOAuth.Field("resource", Resource),
                }), now);
                if (!token.Ok) { problem = Problem(token); return null; }
                var result = new HiggsfieldToken();
                result.AccessToken = token.AccessToken;
                result.RefreshToken = token.RefreshToken ?? "";
                result.ExpiresAtMs = token.ExpiresAtMs;
                result.ClientId = clientId;
                result.ClientSecret = clientSecret;
                return result;
            }
            catch (Exception e)
            {
                problem = "Sign-in failed";
                Log.Error("higgsfield sign-in", e);
                return null;
            }
        }

        // Dynamic client registration (RFC 7591): a public client for this sign-in's loopback address.
        bool Register(string redirect, out string clientId, out string clientSecret)
        {
            clientId = clientSecret = "";
            var body = new Dictionary<string, object>();
            body["client_name"] = "Capsule";
            body["redirect_uris"] = new List<object> { redirect };
            body["grant_types"] = new List<object> { "authorization_code", "refresh_token" };
            body["response_types"] = new List<object> { "code" };
            body["token_endpoint_auth_method"] = "none";
            body["scope"] = Scopes;
            string url = Base + "/oauth2/register";
            string json = Json.Write(body);
            HttpResult reply;
            if (PostJson != null) reply = PostJson(url, json);
            else reply = Http.Send("POST", url, new Dictionary<string, string>(), json, TimeoutMs);
            if (reply.Status != 200 && reply.Status != 201) return false;
            object root = Json.TryParse(reply.Body);
            clientId = Json.Str(Json.Get(root, "client_id")) ?? "";
            clientSecret = Json.Str(Json.Get(root, "client_secret")) ?? "";
            return clientId != "";
        }

        public string AuthUrl(string clientId, string redirect, string challenge, string state)
        {
            return Base + "/oauth2/authorize?" + GoogleOAuth.Form(new List<KeyValuePair<string, string>>
            {
                GoogleOAuth.Field("client_id", clientId),
                GoogleOAuth.Field("redirect_uri", redirect),
                GoogleOAuth.Field("response_type", "code"),
                GoogleOAuth.Field("scope", Scopes),
                GoogleOAuth.Field("code_challenge", challenge),
                GoogleOAuth.Field("code_challenge_method", "S256"),
                GoogleOAuth.Field("state", state),
                GoogleOAuth.Field("resource", Resource),
            });
        }

        // A new access token. The refresh token may be replaced too; the old one is kept when it isn't.
        public TokenResult Refresh(HiggsfieldToken t, long now)
        {
            TokenResult r = ParseToken(Post(Base + "/oauth2/token", new List<KeyValuePair<string, string>>
            {
                GoogleOAuth.Field("grant_type", "refresh_token"),
                GoogleOAuth.Field("refresh_token", t.RefreshToken),
                GoogleOAuth.Field("client_id", t.ClientId),
                GoogleOAuth.Field("client_secret", t.ClientSecret),
                GoogleOAuth.Field("resource", Resource),
            }), now);
            return r;
        }

        HttpResult Post(string url, List<KeyValuePair<string, string>> fields)
        {
            // An empty client_secret isn't sent at all.
            fields.RemoveAll(f => f.Key == "client_secret" && f.Value == "");
            string body = GoogleOAuth.Form(fields);
            if (PostForm != null) return PostForm(url, body);
            var headers = new Dictionary<string, string>();
            headers["Content-Type"] = "application/x-www-form-urlencoded";
            return Http.Send("POST", url, headers, body, TimeoutMs);
        }

        public static TokenResult ParseToken(HttpResult reply, long now) { return GoogleAuth.ParseToken(reply, now); }

        public static string Problem(TokenResult t)
        {
            if (t.Status == 0) return "Couldn't reach Higgsfield (" + t.NoReply + ")";
            if (t.Error == "invalid_grant") return "Higgsfield didn't accept the sign-in. Try again.";
            return "Higgsfield returned HTTP " + t.Status + (t.Error != "" ? " (" + t.Error + ")" : "");
        }
    }

    // What the balance tool said, as far as Capsule could read it.
    public sealed class HiggsfieldBalance
    {
        public double? Credits;     // credits left
        public double? Allowance;   // the credits the plan gives each month, when the tool says
        public string Plan = "";
        public long ResetsAtMs;     // when the credits renew, when the tool says
        public bool Ok { get { return Credits.HasValue; } }

        static readonly string[] CreditKeys = { "credits", "credit_balance", "credits_balance", "balance", "available_credits", "credits_available", "remaining_credits", "credits_remaining", "available", "remaining" };
        static readonly string[] AllowanceKeys = { "monthly_credits", "monthly_allowance", "monthly_limit", "credits_total", "total_credits", "plan_credits", "included_credits", "credits_limit", "credit_limit", "allowance", "limit", "total", "max_credits" };
        static readonly string[] PlanKeys = { "plan", "plan_name", "plan_type", "subscription", "tier", "subscription_plan" };
        static readonly string[] ResetKeys = { "resets_at", "reset_at", "renews_at", "renewal_date", "next_renewal", "next_billing_date", "current_period_end", "period_end", "reset_date" };

        // A tools/call result ({"content": [{"type": "text", "text": ...}], "structuredContent": ...}): its structured part,
        // else each text part, as JSON when it is, else as a sentence ("You have 1,200 credits").
        public static HiggsfieldBalance Parse(object result)
        {
            var found = new Dictionary<string, object>();
            Collect(Json.Get(result, "structuredContent"), found);
            string sentence = "";
            foreach (object part in Json.Arr(Json.Get(result, "content")) ?? new object[0])
            {
                string text = Json.Str(Json.Get(part, "text")) ?? "";
                object parsed = text.TrimStart().StartsWith("{", StringComparison.Ordinal) || text.TrimStart().StartsWith("[", StringComparison.Ordinal) ? Json.TryParse(text) : null;
                if (parsed != null) Collect(parsed, found);
                else sentence += " " + text;
            }
            var b = new HiggsfieldBalance();
            b.Credits = FirstNumber(found, CreditKeys);
            b.Allowance = FirstNumber(found, AllowanceKeys);
            foreach (string key in PlanKeys)
            {
                object v;
                if (found.TryGetValue(key, out v) && v is string && ((string)v).Trim() != "") { b.Plan = ((string)v).Trim(); break; }
            }
            foreach (string key in ResetKeys)
            {
                object v;
                if (!found.TryGetValue(key, out v)) continue;
                long at = v is string ? Clock.ParseIsoMs((string)v) : v is double ? FromEpoch((double)v) : 0;
                if (at > 0) { b.ResetsAtMs = at; break; }
            }
            if (!b.Credits.HasValue && sentence != "")
            {
                Match m = Regex.Match(sentence, @"(\d[\d,]*(?:\.\d+)?)\s*(?:more\s+)?credits?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                double n;
                if (m.Success && double.TryParse(m.Groups[1].Value.Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out n)) b.Credits = n;
                Match plan = Regex.Match(sentence, @"plan\s*[:\-]?\s*([A-Za-z][A-Za-z0-9 ]{1,20})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                if (b.Plan == "" && plan.Success) b.Plan = plan.Groups[1].Value.Trim();
            }
            if (b.Allowance.HasValue && b.Allowance.Value <= 0) b.Allowance = null;
            return b;
        }

        static long FromEpoch(double v) { return (long)(v < 100000000000.0 ? v * 1000 : v); }

        static double? FirstNumber(Dictionary<string, object> found, string[] keys)
        {
            foreach (string key in keys)
            {
                object v;
                if (!found.TryGetValue(key, out v)) continue;
                if (v is double) return (double)v;
                double n;
                if (v is string && double.TryParse(((string)v).Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out n)) return n;
            }
            return null;
        }

        // Every name in the JSON, however deep, with its value: the first of a name wins, so the outermost does.
        static void Collect(object node, Dictionary<string, object> into)
        {
            var o = Json.Obj(node);
            if (o != null)
            {
                foreach (KeyValuePair<string, object> kv in o)
                {
                    string key = kv.Key.ToLowerInvariant();
                    double? number = kv.Value is string ? null : Json.Num(kv.Value);   // JSON integers come as int or long, not double
                    if (number.HasValue || kv.Value is string)
                    {
                        if (!into.ContainsKey(key)) into[key] = number.HasValue ? (object)number.Value : kv.Value;
                    }
                    else Collect(kv.Value, into);
                }
                return;
            }
            object[] a = Json.Arr(node);
            if (a != null) foreach (object item in a) Collect(item, into);
        }
    }

    // What one check of the balance came to.
    public sealed class BalanceFetch
    {
        public HiggsfieldBalance Balance;
        public bool Unauthorized;    // the access token isn't taken (expired or revoked)
        public bool Unreachable;     // no reply at all
        public int Status;
        public string Problem = "";
        public bool Ok { get { return Balance != null && Balance.Ok; } }
    }

    // A small MCP client (streamable HTTP, JSON-RPC): initialize, find the balance tool, call it. One request per call,
    // each answered as JSON or as a server-sent event.
    public sealed class HiggsfieldMcp
    {
        public const string ProtocolVersion = "2025-06-18";
        public string Url = HiggsfieldAuth.McpUrl;
        public Func<string, IDictionary<string, string>, string, HttpResult> Transport;   // set by tests: (url, headers, body)
        public int RequestsSent;
        string toolName = "";   // found once, kept

        public BalanceFetch FetchBalance(string accessToken)
        {
            var fetch = new BalanceFetch();
            string session = "", version = ProtocolVersion;
            var init = new Dictionary<string, object>();
            init["protocolVersion"] = ProtocolVersion;
            init["capabilities"] = new Dictionary<string, object>();
            var info = new Dictionary<string, object>();
            info["name"] = "Capsule";
            info["version"] = AppVersion.Current;
            init["clientInfo"] = info;
            HttpResult http = Rpc(accessToken, "", version, 1, "initialize", init);
            if (!Reached(http, fetch)) return fetch;
            object reply = Reply(http.Body, 1);
            if (Json.Get(reply, "error") != null || Json.Get(reply, "result") == null) return Fail(fetch, http, "Higgsfield's server didn't start a session");
            session = http.McpSession;
            version = Json.Str(Json.Get(reply, "result", "protocolVersion")) ?? version;
            Rpc(accessToken, session, version, 0, "notifications/initialized", null);

            if (toolName == "")
            {
                http = Rpc(accessToken, session, version, 2, "tools/list", new Dictionary<string, object>());
                if (!Reached(http, fetch)) return fetch;
                toolName = PickTool(Json.Get(Reply(http.Body, 2), "result"));
                if (toolName == "") return Fail(fetch, http, "Higgsfield has no credits tool Capsule can read");
            }
            var call = new Dictionary<string, object>();
            call["name"] = toolName;
            call["arguments"] = new Dictionary<string, object>();
            http = Rpc(accessToken, session, version, 3, "tools/call", call);
            if (!Reached(http, fetch)) return fetch;
            object result = Json.Get(Reply(http.Body, 3), "result");
            if (result == null) return Fail(fetch, http, "Higgsfield's credits tool didn't answer");
            fetch.Balance = HiggsfieldBalance.Parse(result);
            if (!fetch.Balance.Ok)
            {
                toolName = "";   // look again next time: it may have been the wrong tool
                return Fail(fetch, http, "Couldn't read the credits from Higgsfield's reply");
            }
            return fetch;
        }

        // Sets what a failed call means; true when it answered 200 or 202.
        static bool Reached(HttpResult http, BalanceFetch fetch)
        {
            fetch.Status = http.Status;
            if (http.Status == 200 || http.Status == 202) return true;
            if (http.Status == 401 || http.Status == 403) { fetch.Unauthorized = true; fetch.Problem = "Higgsfield sign-in expired"; }
            else if (http.Status == 0) { fetch.Unreachable = true; fetch.Problem = "Network error (" + http.Error + ")"; }
            else fetch.Problem = "Higgsfield returned HTTP " + http.Status;
            return false;
        }

        static BalanceFetch Fail(BalanceFetch fetch, HttpResult http, string problem)
        {
            fetch.Status = http.Status;
            fetch.Problem = problem;
            fetch.Balance = null;
            return fetch;
        }

        // The tool that gives the balance: one with "balance" in its name, else "credit", and no required inputs.
        public static string PickTool(object listResult)
        {
            string best = "";
            int rank = 0;
            foreach (object tool in Json.Arr(Json.Get(listResult, "tools")) ?? new object[0])
            {
                string name = Json.Str(Json.Get(tool, "name")) ?? "";
                string lower = name.ToLowerInvariant();
                int r = lower.Contains("balance") ? 2 : lower.Contains("credit") ? 1 : 0;
                object[] required = Json.Arr(Json.Get(tool, "inputSchema", "required"));
                if (r == 0 || (required != null && required.Length > 0)) continue;
                if (r > rank) { best = name; rank = r; }
            }
            return best;
        }

        // The JSON-RPC message answering id, from a plain JSON body or from an event stream's data lines. Null if none.
        public static object Reply(string body, int id)
        {
            if (string.IsNullOrWhiteSpace(body)) return null;
            string text = body.TrimStart();
            if (text.StartsWith("{", StringComparison.Ordinal))
            {
                object one = Json.TryParse(text);
                return one;
            }
            foreach (string line in body.Replace("\r", "").Split('\n'))
            {
                if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
                object message = Json.TryParse(line.Substring(5).Trim());
                double? got = Json.Num(Json.Get(message, "id"));
                if (message != null && got.HasValue && (int)got.Value == id) return message;
            }
            return null;
        }

        // id 0: a notification, which has none and expects no answer.
        HttpResult Rpc(string token, string session, string version, int id, string method, Dictionary<string, object> parameters)
        {
            var message = new Dictionary<string, object>();
            message["jsonrpc"] = "2.0";
            if (id > 0) message["id"] = id;
            message["method"] = method;
            if (parameters != null) message["params"] = parameters;
            var headers = new Dictionary<string, string>();
            headers["Authorization"] = "Bearer " + token;
            headers["Accept"] = "application/json, text/event-stream";
            if (session != "") headers["Mcp-Session-Id"] = session;
            if (id != 1) headers["MCP-Protocol-Version"] = version;
            RequestsSent++;
            string body = Json.Write(message);
            if (Transport != null) return Transport(Url, headers, body);
            return Http.Send("POST", Url, headers, body, 20000);
        }
    }

    // Higgsfield's credits (the Credits tile): the balance tool of its MCP server, behind a sign-in made in the settings.
    public sealed class HiggsfieldUsage : IUsageSource
    {
        readonly string tokenPath;
        readonly HiggsfieldAuth auth;
        readonly HiggsfieldMcp mcp;
        readonly object gate = new object();
        Reading current = new Reading { Provider = "higgsfield" };
        HiggsfieldToken unsaved;   // renewed, but the file couldn't be written: used until it can
        string unsavedFor;         // the refresh token the file still holds then

        public bool LastCheckUnreachable { get; private set; }

        public HiggsfieldUsage(string tokenPath, HiggsfieldAuth auth, HiggsfieldMcp mcp)
        {
            this.tokenPath = tokenPath;
            this.auth = auth;
            this.mcp = mcp;
        }

        public Reading Current { get { lock (gate) return current; } }

        public Reading Poll(long now)
        {
            LastCheckUnreachable = false;
            HiggsfieldToken token = HiggsfieldToken.Load(tokenPath);
            if (token == null) return Publish(new Reading { Provider = "higgsfield", Status = "none" });
            if (unsaved != null)
            {
                if (token.RefreshToken != unsavedFor) unsaved = null;   // another sign-in since
                else
                {
                    token = unsaved;
                    if (HiggsfieldToken.Save(tokenPath, token)) unsaved = null;
                }
            }
            string problem = "";
            if (token.AccessToken == "" || token.ExpiresAtMs - 60 * 1000 <= now)
            {
                if (!Renew(token, now, out problem)) return Failed(problem);
            }
            BalanceFetch fetch = mcp.FetchBalance(token.AccessToken);
            if (fetch.Unauthorized)
            {
                // The token was refused before its time: renew once and ask again.
                if (!Renew(token, now, out problem)) return Failed(problem);
                fetch = mcp.FetchBalance(token.AccessToken);
            }
            LastCheckUnreachable = fetch.Unreachable;
            if (!fetch.Ok) return Failed(fetch.Unauthorized ? "Higgsfield sign-in expired. Sign in again in the settings." : fetch.Problem);
            return Publish(ToReading(fetch.Balance, now));
        }

        bool Renew(HiggsfieldToken token, long now, out string problem)
        {
            problem = "";
            if (token.RefreshToken == "")
            {
                problem = "Higgsfield sign-in expired. Sign in again in the settings.";
                return false;
            }
            string used = token.RefreshToken;
            TokenResult r = auth.Refresh(token, now);
            if (!r.Ok)
            {
                LastCheckUnreachable = r.Status == 0;
                problem = r.Rejected || r.Error == "invalid_client" ? "Higgsfield sign-in expired. Sign in again in the settings." : HiggsfieldAuth.Problem(r);
                return false;
            }
            token.AccessToken = r.AccessToken;
            token.ExpiresAtMs = r.ExpiresAtMs;
            if (!string.IsNullOrEmpty(r.RefreshToken)) token.RefreshToken = r.RefreshToken;
            lock (HiggsfieldToken.FileGate)
            {
                if (!SecretStore.Exists(tokenPath)) return false;   // signed out meanwhile
                HiggsfieldToken saved = HiggsfieldToken.Load(tokenPath);
                string held = saved == null ? used : saved.RefreshToken;
                if (held != used && !(unsaved != null && held == unsavedFor))   // another sign-in meanwhile: that one counts
                {
                    token.AccessToken = saved.AccessToken;
                    token.RefreshToken = saved.RefreshToken;
                    token.ClientId = saved.ClientId;
                    token.ClientSecret = saved.ClientSecret;
                    token.ExpiresAtMs = saved.ExpiresAtMs;
                }
                else if (HiggsfieldToken.Save(tokenPath, token)) unsaved = null;
                else
                {
                    unsaved = token;
                    unsavedFor = held;
                }
            }
            return true;
        }

        Reading Failed(string note)
        {
            if (!SecretStore.Exists(tokenPath)) return Publish(new Reading { Provider = "higgsfield", Status = "none" });   // signed out during the check
            Reading previous = Current;
            Reading kept = previous.Clone();
            kept.Provider = "higgsfield";
            kept.LastCheckFailed = true;
            kept.Note = note;
            if (kept.Windows.Count == 0 && kept.Summary == "") kept.Status = note.Contains("Sign in again") ? "signin" : "error";
            return Publish(kept);
        }

        Reading Publish(Reading r)
        {
            lock (gate) current = r;
            return r;
        }

        // Credits left, and, when the tool gave the monthly allowance, how much of it is used.
        public static Reading ToReading(HiggsfieldBalance b, long now)
        {
            var r = new Reading { Provider = "higgsfield", Status = "ok", DataAtMs = now, Plan = b.Plan };
            r.Summary = Credits(b.Credits.Value);
            if (b.Allowance.HasValue)
            {
                double used = Math.Max(0, Math.Min(100, 100 * (1 - b.Credits.Value / b.Allowance.Value)));
                r.Windows.Add(new LimitWindow { Id = "monthly", Label = "of " + Credits(b.Allowance.Value) + " this month", Used = used, ResetsAtMs = b.ResetsAtMs });
                r.HeadlineId = "monthly";
            }
            else if (b.ResetsAtMs > 0)
                r.Windows.Add(new LimitWindow { Id = "renews", Label = "credits", Used = 0, ResetsAtMs = b.ResetsAtMs });
            return r;
        }

        // "12,345" as "12k", for the notch's small ring; shorter numbers as they are.
        public static string Short(string credits)
        {
            double n;
            if (!double.TryParse(credits, NumberStyles.Number, CultureInfo.CurrentCulture, out n) || credits.Length <= 5) return credits;
            return n >= 1000000 ? (n / 1000000).ToString("0.#", CultureInfo.CurrentCulture) + "M" : Math.Round(n / 1000).ToString("0", CultureInfo.CurrentCulture) + "k";
        }

        public static string Credits(double v)
        {
            return v.ToString(Math.Abs(v - Math.Round(v)) < 0.005 ? "N0" : "N1", CultureInfo.CurrentCulture);
        }
    }

    // The sign-in's progress, for the settings: waiting for the browser, or done. Built on the UI thread, which the
    // sign-in's result is handed back to.
    public sealed class HiggsfieldConnection
    {
        readonly string tokenPath;
        readonly HiggsfieldAuth auth;
        readonly TaskScheduler ui;

        public bool SigningIn { get; private set; }
        public string Status { get; private set; }
        public event Action Changed;   // raised on the UI thread

        public HiggsfieldConnection(string tokenPath, HiggsfieldAuth auth)
        {
            this.tokenPath = tokenPath;
            this.auth = auth;
            ui = TaskScheduler.FromCurrentSynchronizationContext();
            Status = "";
        }

        public bool SignedIn { get { return SecretStore.Exists(tokenPath) && HiggsfieldToken.Load(tokenPath) != null; } }

        public void SignIn()
        {
            if (SigningIn) return;
            SigningIn = true;
            Status = "Finish signing in in your browser";
            Raise();
            Task.Run(() =>
            {
                string problem;
                HiggsfieldToken token = auth.SignIn(HiggsfieldAuth.SignInTimeoutMs, Clock.NowMs(), out problem);
                if (token != null && !HiggsfieldToken.Save(tokenPath, token)) { token = null; problem = "Couldn't save the sign-in"; }
                return Tuple.Create(token != null, problem);
            }).ContinueWith(t =>
            {
                SigningIn = false;
                Status = t.IsFaulted ? "Sign-in failed" : t.Result.Item2;
                Raise();
                if (!t.IsFaulted && t.Result.Item1 && Signed != null) Signed();
            }, ui);
        }

        public event Action Signed;   // a sign-in worked; raised on the UI thread

        public void Cancel() { auth.Cancel(); }

        public void SignOut()
        {
            HiggsfieldToken.Delete(tokenPath);
            Status = "";
            Raise();
        }

        void Raise() { if (Changed != null) Changed(); }
    }
}
