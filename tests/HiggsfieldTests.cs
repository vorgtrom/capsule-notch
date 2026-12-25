using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Capsule
{
    public static class HiggsfieldTests
    {
        const long Now = 1790683200000;   // 2026-09-29 12:00 UTC

        public static void Run()
        {
            ReadsAStructuredBalance();
            ReadsABalanceGivenAsJsonText();
            ReadsABalanceGivenAsASentence();
            RefusesAReplyWithoutCredits();
            PicksTheBalanceTool();
            ReadsJsonAndEventStreamReplies();
            FetchesTheBalanceOverMcp();
            RemembersTheToolAndReportsAnExpiredSignIn();
            MakesAReadingWithAndWithoutAnAllowance();
            ShowsCreditsOnTheTile();
            KeepsTheTokenEncrypted();
            RenewsAnExpiredToken();
            SignedOutHasNothingToShow();
            SigningOutDuringARenewalSticks();
            ASignInDuringARenewalIsKept();
            ARenewedTokenThatCouldntBeSavedIsStillUsed();
        }

        static HiggsfieldAuth Renewing(Action meanwhile, List<string> sent)
        {
            return new HiggsfieldAuth
            {
                PostForm = delegate(string url, string body)
                {
                    sent.Add(body);
                    if (meanwhile != null) meanwhile();
                    return new HttpResult { Status = 200, Body = "{\"access_token\":\"new" + sent.Count + "\",\"refresh_token\":\"r" + (sent.Count + 1) + "\",\"expires_in\":3600}" };
                }
            };
        }

        static string Expired()
        {
            string path = Path.Combine(TestRunner.NewTempDir(), "hf.bin");
            HiggsfieldToken.Save(path, new HiggsfieldToken { AccessToken = "old", RefreshToken = "r1", ClientId = "cid", ExpiresAtMs = Now - 1000 });
            return path;
        }

        static void SigningOutDuringARenewalSticks()
        {
            string path = Expired();
            var usage = new HiggsfieldUsage(path, Renewing(delegate { HiggsfieldToken.Delete(path); }, new List<string>()), new HiggsfieldMcp { Transport = new FakeServer().Handle });
            Reading r = usage.Poll(Now);
            TestRunner.Check(!File.Exists(path), "signed out while the token was renewed: it isn't written back");
            TestRunner.Eq("none", r.Status, "and there is nothing to show");
        }

        static void ASignInDuringARenewalIsKept()
        {
            string path = Expired();
            var server = new FakeServer();
            Action signIn = delegate { HiggsfieldToken.Save(path, new HiggsfieldToken { AccessToken = "other", RefreshToken = "other-r", ClientId = "cid2", ExpiresAtMs = Now + 3600000 }); };
            new HiggsfieldUsage(path, Renewing(signIn, new List<string>()), new HiggsfieldMcp { Transport = server.Handle }).Poll(Now);
            TestRunner.Eq("other-r", HiggsfieldToken.Load(path).RefreshToken, "a sign-in made meanwhile isn't overwritten");
            TestRunner.Eq("Bearer other", server.Token, "and is the one used");
        }

        static void ARenewedTokenThatCouldntBeSavedIsStillUsed()
        {
            string path = Expired();
            var sent = new List<string>();
            var usage = new HiggsfieldUsage(path, Renewing(null, sent), new HiggsfieldMcp { Transport = new FakeServer().Handle });
            File.SetAttributes(path, FileAttributes.ReadOnly);
            try { usage.Poll(Now); }
            finally { File.SetAttributes(path, FileAttributes.Normal); }
            TestRunner.Eq("r1", HiggsfieldToken.Load(path).RefreshToken, "the file couldn't be replaced");
            usage.Poll(Now + 60000);
            TestRunner.Eq(1, sent.Count, "the renewed token is used without another renewal");
            TestRunner.Eq("r2", HiggsfieldToken.Load(path).RefreshToken, "and saved once the file can be written");
        }

        static object Parsed(string json) { return Json.TryParse(json); }

        static void ReadsAStructuredBalance()
        {
            HiggsfieldBalance b = HiggsfieldBalance.Parse(Parsed("{\"structuredContent\":{\"credits\":1240,\"plan\":\"Creator\",\"monthly_credits\":2000,\"renews_at\":\"2026-10-01T00:00:00Z\"}}"));
            TestRunner.Check(b.Ok, "credits read");
            TestRunner.Near(1240, b.Credits.Value, "credits");
            TestRunner.Near(2000, b.Allowance.Value, "allowance");
            TestRunner.Eq("Creator", b.Plan, "plan");
            TestRunner.Eq(Clock.ParseIsoMs("2026-10-01T00:00:00Z"), b.ResetsAtMs, "renewal");
        }

        static void ReadsABalanceGivenAsJsonText()
        {
            HiggsfieldBalance b = HiggsfieldBalance.Parse(Parsed("{\"content\":[{\"type\":\"text\",\"text\":\"{\\\"balance\\\":{\\\"available\\\":\\\"87.5\\\"},\\\"subscription\\\":\\\"Pro\\\"}\"}]}"));
            TestRunner.Check(b.Ok, "credits read from nested text JSON");
            TestRunner.Near(87.5, b.Credits.Value, "string number");
            TestRunner.Eq("Pro", b.Plan, "plan");
            TestRunner.Check(!b.Allowance.HasValue, "no allowance said");
        }

        static void ReadsABalanceGivenAsASentence()
        {
            HiggsfieldBalance b = HiggsfieldBalance.Parse(Parsed("{\"content\":[{\"type\":\"text\",\"text\":\"You have 1,234 credits left. Plan: Ultra\"}]}"));
            TestRunner.Check(b.Ok, "credits read from a sentence");
            TestRunner.Near(1234, b.Credits.Value, "credits");
            TestRunner.Eq("Ultra", b.Plan, "plan");
        }

        static void RefusesAReplyWithoutCredits()
        {
            TestRunner.Check(!HiggsfieldBalance.Parse(Parsed("{\"content\":[{\"type\":\"text\",\"text\":\"Nothing here\"}]}")).Ok, "no number, no balance");
            TestRunner.Check(!HiggsfieldBalance.Parse(null).Ok, "no result");
        }

        static void PicksTheBalanceTool()
        {
            object list = Parsed("{\"tools\":[{\"name\":\"generate_image\",\"inputSchema\":{\"required\":[\"prompt\"]}},"
                + "{\"name\":\"list_credit_packs\",\"inputSchema\":{}},{\"name\":\"get_balance\",\"inputSchema\":{\"type\":\"object\"}}]}");
            TestRunner.Eq("get_balance", HiggsfieldMcp.PickTool(list), "balance beats credit");
            TestRunner.Eq("", HiggsfieldMcp.PickTool(Parsed("{\"tools\":[{\"name\":\"get_balance\",\"inputSchema\":{\"required\":[\"x\"]}}]}")), "a tool that needs input is no use");
            TestRunner.Eq("", HiggsfieldMcp.PickTool(null), "no list");
        }

        static void ReadsJsonAndEventStreamReplies()
        {
            TestRunner.Check(HiggsfieldMcp.Reply("{\"jsonrpc\":\"2.0\",\"id\":1,\"result\":{}}", 1) != null, "plain JSON");
            string sse = "event: message\r\ndata: {\"jsonrpc\":\"2.0\",\"method\":\"notifications/x\"}\r\n\r\nevent: message\r\ndata: {\"jsonrpc\":\"2.0\",\"id\":3,\"result\":{\"ok\":true}}\r\n\r\n";
            TestRunner.Check(Json.Get(HiggsfieldMcp.Reply(sse, 3), "result", "ok") as bool? == true, "the event that answers id 3");
            TestRunner.Check(HiggsfieldMcp.Reply(sse, 9) == null, "none for another id");
            TestRunner.Check(HiggsfieldMcp.Reply("", 1) == null, "empty");
        }

        sealed class FakeServer
        {
            public List<string> Methods = new List<string>();
            public int Unauthorized;   // answer this many calls 401 first
            public string CallText = "{\"credits\":500,\"plan\":\"Basic\"}";
            public string Token = "";

            public HttpResult Handle(string url, IDictionary<string, string> headers, string body)
            {
                if (Unauthorized > 0) { Unauthorized--; return new HttpResult { Status = 401 }; }
                string auth;
                headers.TryGetValue("Authorization", out auth);
                Token = auth;
                object msg = Json.TryParse(body);
                string method = Json.Str(Json.Get(msg, "method"));
                Methods.Add(method);
                if (method == "notifications/initialized") return new HttpResult { Status = 202 };
                if (method == "initialize")
                    return new HttpResult { Status = 200, McpSession = "sess-1", Body = "{\"jsonrpc\":\"2.0\",\"id\":1,\"result\":{\"protocolVersion\":\"2025-06-18\"}}" };
                if (method == "tools/list")
                    return new HttpResult { Status = 200, Body = "event: message\ndata: {\"jsonrpc\":\"2.0\",\"id\":2,\"result\":{\"tools\":[{\"name\":\"balance\",\"inputSchema\":{}}]}}\n\n" };
                var result = new Dictionary<string, object>();
                var part = new Dictionary<string, object>();
                part["type"] = "text";
                part["text"] = CallText;
                result["content"] = new List<object> { part };
                var reply = new Dictionary<string, object>();
                reply["jsonrpc"] = "2.0";
                reply["id"] = 3;
                reply["result"] = result;
                return new HttpResult { Status = 200, Body = Json.Write(reply) };
            }
        }

        static void FetchesTheBalanceOverMcp()
        {
            var server = new FakeServer();
            var mcp = new HiggsfieldMcp { Transport = server.Handle };
            BalanceFetch f = mcp.FetchBalance("tok-1");
            TestRunner.Check(f.Ok, "fetched");
            TestRunner.Near(500, f.Balance.Credits.Value, "credits");
            TestRunner.Eq("Basic", f.Balance.Plan, "plan");
            TestRunner.Eq("Bearer tok-1", server.Token, "the access token goes in the header");
            TestRunner.Eq("initialize,notifications/initialized,tools/list,tools/call", string.Join(",", server.Methods.ToArray()), "the calls, in order");
        }

        static void RemembersTheToolAndReportsAnExpiredSignIn()
        {
            var server = new FakeServer();
            var mcp = new HiggsfieldMcp { Transport = server.Handle };
            mcp.FetchBalance("t");
            server.Methods.Clear();
            mcp.FetchBalance("t");
            TestRunner.Eq("initialize,notifications/initialized,tools/call", string.Join(",", server.Methods.ToArray()), "the tool is found once");
            server.Unauthorized = 1;
            BalanceFetch f = mcp.FetchBalance("t");
            TestRunner.Check(f.Unauthorized && !f.Ok, "a 401 means sign in again");
            server.CallText = "nothing useful";
            f = mcp.FetchBalance("t");
            TestRunner.Check(!f.Ok && !f.Unauthorized && f.Problem != "", "an unreadable reply is a problem, not a sign-out");
        }

        static void MakesAReadingWithAndWithoutAnAllowance()
        {
            Reading withAllowance = HiggsfieldUsage.ToReading(new HiggsfieldBalance { Credits = 500, Allowance = 2000, Plan = "Pro", ResetsAtMs = Now + 86400000L * 3 }, Now);
            TestRunner.Eq("higgsfield", withAllowance.Provider, "provider");
            TestRunner.Eq("500", withAllowance.Summary, "credits as text");
            TestRunner.Near(75, withAllowance.Headline.Used, "75 % of the month used");
            Reading without = HiggsfieldUsage.ToReading(new HiggsfieldBalance { Credits = 500 }, Now);
            TestRunner.Check(without.Windows.Count == 0, "no allowance, no bar");
            Reading over = HiggsfieldUsage.ToReading(new HiggsfieldBalance { Credits = 2500, Allowance = 2000 }, Now);
            TestRunner.Near(0, over.Headline.Used, "more than the allowance (top-ups) is not negative use");
            Reading back = Reading.FromJson(Json.TryParse(Json.Write(withAllowance.ToJson())));
            TestRunner.Eq("500", back.Summary, "the summary survives the cache");
        }

        static void ShowsCreditsOnTheTile()
        {
            Reading r = HiggsfieldUsage.ToReading(new HiggsfieldBalance { Credits = 500, Allowance = 2000, Plan = "Pro", ResetsAtMs = Now + 3600000L }, Now);
            UsageTile t = UsageTile.From(r, Now, CultureInfo.InvariantCulture);
            TestRunner.Eq("Higgsfield", t.Title, "title");
            TestRunner.Eq("500 credits left", t.Percent, "headline");
            TestRunner.Check(t.ShowBar, "bar with an allowance");
            TestRunner.Eq("Pro", t.Plan, "plan");
            UsageTile plain = UsageTile.From(HiggsfieldUsage.ToReading(new HiggsfieldBalance { Credits = 3 }, Now), Now, CultureInfo.InvariantCulture);
            TestRunner.Check(!plain.ShowBar, "no bar without one");
            UsageTile checking = UsageTile.From(new Reading { Provider = "higgsfield", Status = "none" }, Now, CultureInfo.InvariantCulture);
            TestRunner.Eq("Checking…", checking.Note, "before the first answer");
        }

        static void KeepsTheTokenEncrypted()
        {
            string path = Path.Combine(TestRunner.NewTempDir(), "hf.bin");
            var t = new HiggsfieldToken { AccessToken = "acc-SECRET", RefreshToken = "ref-SECRET", ClientId = "cid", ExpiresAtMs = Now };
            TestRunner.Check(HiggsfieldToken.Save(path, t), "saved");
            TestRunner.Check(!File.ReadAllText(path).Contains("acc-SECRET"), "not in plain text");
            HiggsfieldToken back = HiggsfieldToken.Load(path);
            TestRunner.Eq("ref-SECRET", back.RefreshToken, "read back");
            TestRunner.Eq("cid", back.ClientId, "client");
            TestRunner.Check(HiggsfieldToken.FromJson("{\"access\":\"x\"}") == null, "no client, no sign-in");
        }

        static void RenewsAnExpiredToken()
        {
            string path = Path.Combine(TestRunner.NewTempDir(), "hf.bin");
            HiggsfieldToken.Save(path, new HiggsfieldToken { AccessToken = "old", RefreshToken = "r1", ClientId = "cid", ExpiresAtMs = Now - 1000 });
            string form = "";
            var auth = new HiggsfieldAuth
            {
                PostForm = delegate(string url, string body)
                {
                    form = body;
                    return new HttpResult { Status = 200, Body = "{\"access_token\":\"new\",\"refresh_token\":\"r2\",\"expires_in\":3600}" };
                }
            };
            var server = new FakeServer();
            var usage = new HiggsfieldUsage(path, auth, new HiggsfieldMcp { Transport = server.Handle });
            Reading r = usage.Poll(Now);
            TestRunner.Eq("ok", r.Status, "read");
            TestRunner.Eq("Bearer new", server.Token, "with the renewed token");
            TestRunner.Check(form.Contains("grant_type=refresh_token") && form.Contains("refresh_token=r1") && form.Contains("client_id=cid"), "asked to refresh");
            TestRunner.Check(!form.Contains("client_secret"), "no empty client secret");
            HiggsfieldToken saved = HiggsfieldToken.Load(path);
            TestRunner.Eq("r2", saved.RefreshToken, "the new refresh token is kept");
            TestRunner.Eq(Now + 3600000L, saved.ExpiresAtMs, "expiry");

            // The refresh token is no longer taken: sign in again, and the last credits stay.
            var rejecting = new HiggsfieldAuth { PostForm = delegate { return new HttpResult { Status = 400, Body = "{\"error\":\"invalid_grant\"}" }; } };
            HiggsfieldToken.Save(path, new HiggsfieldToken { AccessToken = "old", RefreshToken = "r1", ClientId = "cid", ExpiresAtMs = Now - 1000 });
            Reading kept = new HiggsfieldUsage(path, rejecting, new HiggsfieldMcp { Transport = server.Handle }).Poll(Now);
            TestRunner.Check(kept.Status == "signin" && kept.Note.Contains("Sign in again"), "asks to sign in again");
        }

        static void SignedOutHasNothingToShow()
        {
            string path = Path.Combine(TestRunner.NewTempDir(), "none.bin");
            var usage = new HiggsfieldUsage(path, new HiggsfieldAuth(), new HiggsfieldMcp { Transport = delegate { throw new InvalidOperationException("no calls"); } });
            Reading r = usage.Poll(Now);
            TestRunner.Eq("none", r.Status, "no sign-in, no reading");
        }
    }
}
