using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Shopping.Tests.Integration.Infrastructure;

namespace Shopping.Tests.Integration;

/// <summary>
/// End-user authentication through the real pipeline and real PostgreSQL: sign-in, generic failures (no user
/// enumeration), lockout and the per-IP sign-in limit, CSRF on every state-changing call, server-side session revocation,
/// session fixation, expiry, forged cookies, the shared Data Protection key ring, the demo accounts, password hashing,
/// and that the catalog, the conversations and the old anonymous owner are all closed to anonymous callers.
/// No AI is called anywhere here.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class AuthApiTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private string _connection = null!;
    private ApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _connection = await postgres.CreateDatabaseAsync($"t_auth_{Guid.NewGuid():N}"[..30]);
        _factory = new ApiFactory(_connection);
    }

    public async ValueTask DisposeAsync() => await _factory.DisposeAsync();

    private static string WithoutIds(string body) => Regex.Replace(body, "\"(correlationId|traceId)\":\"[^\"]*\"", "");

    [Fact]
    public async Task A_valid_sign_in_sets_an_httponly_strict_host_cookie_and_returns_only_the_email()
    {
        await Browser.EnsureUserAsync(_factory, "ok@forma.test");
        using var browser = await _factory.AnonymousAsync(Ct);
        var me = await browser.Http.GetFromJsonAsync<JsonElement>("/api/auth/me", Ct);
        Assert.False(me.GetProperty("authenticated").GetBoolean());

        var response = await browser.LoginAsync("  OK@forma.test ", Browser.TestPassword, Ct); // email is normalized
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.Equal("""{"authenticated":true,"user":{"email":"ok@forma.test"}}""", body);
        var session = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("forma_session=", StringComparison.Ordinal));
        Assert.Contains("httponly", session, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", session, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/", session, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("domain=", session, StringComparison.OrdinalIgnoreCase);
        var xsrf = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("XSRF-TOKEN=", StringComparison.Ordinal));
        Assert.DoesNotContain("httponly", xsrf, StringComparison.OrdinalIgnoreCase); // Angular must read it
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());

        me = await browser.Http.GetFromJsonAsync<JsonElement>("/api/auth/me", Ct);
        Assert.True(me.GetProperty("authenticated").GetBoolean());
        Assert.Equal("ok@forma.test", me.GetProperty("user").GetProperty("email").GetString());
        Assert.Equal(["email"], me.GetProperty("user").EnumerateObject().Select(p => p.Name)); // no id, hash or stamps
    }

    [Fact]
    public async Task In_production_the_cookies_are_secure_host_prefixed()
    {
        await using var factory = new ApiFactory(_connection, overrides: new Dictionary<string, string?> { ["PublicApi:SecureCookie"] = "true" });
        await Browser.EnsureUserAsync(factory, "secure@forma.test");
        var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        var me = await client.GetAsync("/api/auth/me", Ct);
        var cookies = me.Headers.GetValues("Set-Cookie").ToList();
        Assert.Contains(cookies, c => c.StartsWith("__Host-forma_af=", StringComparison.Ordinal) && c.Contains("secure", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(cookies, c => c.StartsWith("XSRF-TOKEN=", StringComparison.Ordinal) && c.Contains("secure", StringComparison.OrdinalIgnoreCase));

        using var login = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new { email = "secure@forma.test", password = Browser.TestPassword }),
        };
        login.Headers.Add("Cookie", string.Join("; ", cookies.Select(c => c.Split(';')[0])));
        login.Headers.Add("X-XSRF-TOKEN", cookies.Single(c => c.StartsWith("XSRF-TOKEN=", StringComparison.Ordinal)).Split(';')[0]["XSRF-TOKEN=".Length..]);
        var signedIn = await client.SendAsync(login, Ct);
        Assert.Equal(HttpStatusCode.OK, signedIn.StatusCode);
        var session = signedIn.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("__Host-forma_session=", StringComparison.Ordinal));
        Assert.Contains("secure", session, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", session, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Behind_a_TLS_terminating_proxy_sign_in_works_over_plain_http_with_forwarded_proto()
    {
        // Cloud Run: the app receives plain HTTP and the front end says X-Forwarded-Proto: https.
        await using var factory = new ApiFactory(_connection, overrides: new Dictionary<string, string?>
        {
            ["PublicApi:SecureCookie"] = "true",
            ["PublicApi:TrustForwardedHeaders"] = "true",
        });
        await Browser.EnsureUserAsync(factory, "proxied@forma.test");
        var client = factory.CreateClient(new() { BaseAddress = new Uri("http://localhost"), HandleCookies = false });
        using var meRequest = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        meRequest.Headers.Add("X-Forwarded-Proto", "https");
        meRequest.Headers.Add("X-Forwarded-For", "203.0.113.7");
        var me = await client.SendAsync(meRequest, Ct);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        var cookies = me.Headers.GetValues("Set-Cookie").ToList();
        Assert.Contains(cookies, c => c.StartsWith("__Host-forma_af=", StringComparison.Ordinal));

        using var login = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new { email = "proxied@forma.test", password = Browser.TestPassword }),
        };
        login.Headers.Add("X-Forwarded-Proto", "https");
        login.Headers.Add("X-Forwarded-For", "203.0.113.7");
        login.Headers.Add("Cookie", string.Join("; ", cookies.Select(c => c.Split(';')[0])));
        login.Headers.Add("X-XSRF-TOKEN", cookies.Single(c => c.StartsWith("XSRF-TOKEN=", StringComparison.Ordinal)).Split(';')[0]["XSRF-TOKEN=".Length..]);
        var signedIn = await client.SendAsync(login, Ct);
        Assert.Equal(HttpStatusCode.OK, signedIn.StatusCode);
        Assert.Contains(signedIn.Headers.GetValues("Set-Cookie"), c => c.StartsWith("__Host-forma_session=", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Wrong_password_and_unknown_email_get_the_same_generic_401()
    {
        await Browser.EnsureUserAsync(_factory, "known@forma.test");
        using var browser = await _factory.AnonymousAsync(Ct);
        var wrong = await browser.LoginAsync("known@forma.test", "Not-The-Passw0rd!", Ct);
        var unknown = await browser.LoginAsync("nobody@forma.test", "Not-The-Passw0rd!", Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        var wrongBody = await wrong.Content.ReadAsStringAsync(Ct);
        Assert.Contains("invalid_credentials", wrongBody);
        Assert.Equal(WithoutIds(wrongBody), WithoutIds(await unknown.Content.ReadAsStringAsync(Ct)));
        Assert.DoesNotContain(wrong.Headers, h => h.Key == "Set-Cookie" && h.Value.Any(v => v.StartsWith("forma_session=", StringComparison.Ordinal)));
        Assert.False((await browser.Http.GetFromJsonAsync<JsonElement>("/api/auth/me", Ct)).GetProperty("authenticated").GetBoolean());
    }

    [Theory]
    [InlineData(null, "x")]
    [InlineData("not-an-email", "Test-Passw0rd!")]
    [InlineData("a@forma.test", "")]
    [InlineData("a@forma.test", null)]
    public async Task Malformed_sign_in_input_is_a_400(string? email, string? password)
    {
        using var browser = await _factory.AnonymousAsync(Ct);
        var response = await browser.Http.PostAsJsonAsync("/api/auth/login", new { email, password }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("invalid_login_request", await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Overlong_sign_in_input_is_rejected_before_any_lookup()
    {
        using var browser = await _factory.AnonymousAsync(Ct);
        var longEmail = await browser.LoginAsync(new string('a', 250) + "@forma.test", "x", Ct);
        var longPassword = await browser.LoginAsync("a@forma.test", new string('x', 129), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, longEmail.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, longPassword.StatusCode);
    }

    [Fact]
    public async Task Every_state_changing_call_without_the_anti_forgery_token_is_refused()
    {
        await Browser.EnsureUserAsync(_factory, "csrf@forma.test");
        using var browser = await _factory.AnonymousAsync(Ct);

        // Sign-in itself (login CSRF): a forged request without the header does not sign anyone in.
        using (var forged = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        { Content = JsonContent.Create(new { email = "csrf@forma.test", password = Browser.TestPassword }) })
        {
            forged.Options.Set(BrowserClient.NoXsrf, true);
            var refused = await browser.Http.SendAsync(forged, Ct);
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Contains("csrf_failed", await refused.Content.ReadAsStringAsync(Ct));
        }
        Assert.Equal(HttpStatusCode.OK, (await browser.LoginAsync("csrf@forma.test", Browser.TestPassword, Ct)).StatusCode);
        var id = (await (await browser.Http.PostAsync("/api/conversations", null, Ct)).Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();

        var calls = new (HttpMethod Method, string Path)[]
        {
            (HttpMethod.Post, "/api/conversations"), (HttpMethod.Post, $"/api/conversations/{id}/messages"),
            (HttpMethod.Delete, $"/api/conversations/{id}"), (HttpMethod.Delete, "/api/conversations"), (HttpMethod.Post, "/api/auth/logout"),
        };
        foreach (var (method, path) in calls)
        {
            foreach (var token in new[] { null, "forged-token" })
            {
                using var request = new HttpRequestMessage(method, path);
                if (path.EndsWith("messages", StringComparison.Ordinal)) request.Content = JsonContent.Create(new { clientMessageId = "m-1", text = "שלום" });
                request.Options.Set(BrowserClient.NoXsrf, true);
                if (token is not null) request.Headers.Add("X-XSRF-TOKEN", token);
                var response = await browser.Http.SendAsync(request, Ct);
                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
                Assert.Contains("csrf_failed", await response.Content.ReadAsStringAsync(Ct));
            }
        }
        Assert.Equal(1L, await Db.ScalarAsync<long>(_connection, "SELECT count(*) FROM conversations"));     // nothing created or deleted
        Assert.True((await browser.Http.GetFromJsonAsync<JsonElement>("/api/auth/me", Ct)).GetProperty("authenticated").GetBoolean()); // not signed out
    }

    [Fact]
    public async Task Another_users_anti_forgery_token_does_not_validate()
    {
        using var alice = await _factory.SignedInAsync(Ct);
        using var bob = await _factory.SignedInAsync(Ct);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/conversations");
        request.Options.Set(BrowserClient.NoXsrf, true);
        request.Headers.Add("X-XSRF-TOKEN", alice.Cookie("XSRF-TOKEN")!.Value);
        Assert.Equal(HttpStatusCode.BadRequest, (await bob.Http.SendAsync(request, Ct)).StatusCode);
    }

    [Fact]
    public async Task Sign_out_revokes_the_session_on_the_server_so_a_copied_cookie_is_refused()
    {
        using var browser = await _factory.SignedInAsync(Ct);
        var stolen = browser.Cookie("forma_session")!.Value;
        Assert.Equal(1L, await Db.ScalarAsync<long>(_connection, "SELECT count(*) FROM auth_sessions"));

        Assert.Equal(HttpStatusCode.NoContent, (await browser.LogoutAsync(Ct)).StatusCode);
        Assert.Null(browser.Cookie("forma_session"));
        Assert.Equal(0L, await Db.ScalarAsync<long>(_connection, "SELECT count(*) FROM auth_sessions"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.Http.GetAsync("/api/conversations", Ct)).StatusCode);

        // The cookie value saved before sign-out is still validly encrypted, but its session no longer exists.
        using var replay = _factory.CreateClient(new() { HandleCookies = false });
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/conversations");
        request.Headers.Add("Cookie", $"forma_session={stolen}");
        var refused = await replay.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        Assert.Contains("not_authenticated", await refused.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Signing_out_one_browser_keeps_other_sessions_of_the_same_account()
    {
        await Browser.EnsureUserAsync(_factory, "shared@forma.test");
        using var first = await _factory.SignedInAsync(Ct, "shared@forma.test");
        using var second = await _factory.SignedInAsync(Ct, "shared@forma.test");
        Assert.Equal(HttpStatusCode.NoContent, (await first.LogoutAsync(Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await first.Http.GetAsync("/api/conversations", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await second.Http.GetAsync("/api/conversations", Ct)).StatusCode);
    }

    [Fact]
    public async Task Signing_in_again_issues_a_new_session_and_revokes_the_previous_one()
    {
        await Browser.EnsureUserAsync(_factory, "a@forma.test");
        await Browser.EnsureUserAsync(_factory, "b@forma.test");
        using var browser = await _factory.SignedInAsync(Ct, "a@forma.test");
        var before = browser.Cookie("forma_session")!.Value;
        var firstSession = await Db.ScalarAsync<Guid>(_connection, "SELECT id FROM auth_sessions");

        Assert.Equal(HttpStatusCode.OK, (await browser.LoginAsync("b@forma.test", Browser.TestPassword, Ct)).StatusCode);
        Assert.NotEqual(before, browser.Cookie("forma_session")!.Value);
        Assert.Equal(0L, await Db.ScalarAsync<long>(_connection, "SELECT count(*) FROM auth_sessions WHERE id = $1", firstSession));
        Assert.Equal("b@forma.test", (await browser.Http.GetFromJsonAsync<JsonElement>("/api/auth/me", Ct)).GetProperty("user").GetProperty("email").GetString());

        using var replay = _factory.CreateClient(new() { HandleCookies = false });
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/conversations");
        request.Headers.Add("Cookie", $"forma_session={before}");
        Assert.Equal(HttpStatusCode.Unauthorized, (await replay.SendAsync(request, Ct)).StatusCode);
    }

    [Fact]
    public async Task An_expired_session_is_refused_even_with_a_valid_cookie()
    {
        using var browser = await _factory.SignedInAsync(Ct);
        await Db.ExecuteAsync(_connection, "UPDATE auth_sessions SET created_at = now() - interval '8 days', expires_at = now() - interval '1 day'");
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.Http.GetAsync("/api/conversations", Ct)).StatusCode);
        Assert.False((await browser.Http.GetFromJsonAsync<JsonElement>("/api/auth/me", Ct)).GetProperty("authenticated").GetBoolean());
    }

    [Theory]
    [InlineData("forma_session=garbage")]
    [InlineData("forma_session=CfDJ8AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("elad_owner=abc.def")] // the Phase 5 anonymous owner cookie means nothing any more
    public async Task A_forged_or_old_cookie_is_not_a_session(string cookie)
    {
        using var client = _factory.CreateClient(new() { HandleCookies = false });
        foreach (var path in new[] { "/api/conversations", "/api/catalog/categories", $"/api/conversations/{Guid.NewGuid()}" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Add("Cookie", cookie);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(request, Ct)).StatusCode);
        }
    }

    [Fact]
    public async Task The_store_needs_a_session_but_health_the_app_shell_and_sign_in_do_not()
    {
        using var anonymous = _factory.CreateClient();
        foreach (var path in new[] { "/api/catalog/categories", "/api/catalog/products", "/api/catalog/products/city-running-shoe", "/api/conversations" })
        {
            var response = await anonymous.GetAsync(path, Ct);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode); // a JSON 401, never a redirect to a login page
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
            Assert.Null(response.Headers.Location);
        }
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync("/health/live", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync("/health/ready", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync("/api/auth/me", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync("/api/no-such-route", Ct)).StatusCode);

        using var signedIn = await _factory.SignedInAsync(Ct);
        Assert.Equal(HttpStatusCode.OK, (await signedIn.Http.GetAsync("/api/catalog/categories", Ct)).StatusCode);
    }

    [Fact]
    public async Task A_signed_in_user_is_not_an_internal_service()
    {
        using var browser = await _factory.SignedInAsync(Ct);
        var response = await browser.Http.PostAsJsonAsync("/internal/tools/skeleton/lookup-sku", new { sku = "SKL-001" }, Ct);
        Assert.Contains(response.StatusCode, new[] { HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden });
    }

    [Fact]
    public async Task Repeated_failures_lock_the_account_briefly_with_the_same_generic_answer()
    {
        await Browser.EnsureUserAsync(_factory, "lock@forma.test");
        using var browser = await _factory.AnonymousAsync(Ct);
        for (var i = 0; i < 10; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await browser.LoginAsync("lock@forma.test", "Wrong-Passw0rd!", Ct)).StatusCode);

        var locked = await browser.LoginAsync("lock@forma.test", Browser.TestPassword, Ct); // right password, locked
        Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode);
        Assert.Contains("invalid_credentials", await locked.Content.ReadAsStringAsync(Ct));
        var lockoutEnd = await Db.ScalarAsync<DateTime>(_connection, "SELECT lockout_end FROM users WHERE normalized_email = 'LOCK@FORMA.TEST'");
        Assert.InRange(lockoutEnd - DateTime.UtcNow, TimeSpan.Zero, TimeSpan.FromMinutes(1.1)); // short: public accounts stay usable

        await Db.ExecuteAsync(_connection, "UPDATE users SET lockout_end = now() - interval '1 second' WHERE normalized_email = 'LOCK@FORMA.TEST'");
        Assert.Equal(HttpStatusCode.OK, (await browser.LoginAsync("lock@forma.test", Browser.TestPassword, Ct)).StatusCode);
    }

    [Fact]
    public async Task Sign_in_attempts_are_limited_per_client_ip()
    {
        await using var factory = new ApiFactory(_connection, overrides: new Dictionary<string, string?> { ["PublicApi:RateLimits:LoginsPerMinute"] = "3" });
        using var browser = await factory.AnonymousAsync(Ct);
        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await browser.LoginAsync($"x{i}@forma.test", "Wrong-Passw0rd!", Ct)).StatusCode);
        var limited = await browser.LoginAsync("x@forma.test", "Wrong-Passw0rd!", Ct);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Contains("rate_limited", await limited.Content.ReadAsStringAsync(Ct));
        Assert.True(limited.Headers.RetryAfter is not null);
    }

    [Fact]
    public async Task Passwords_are_stored_only_as_salted_pbkdf2_hashes()
    {
        await Browser.EnsureUserAsync(_factory, "h1@forma.test");
        await Browser.EnsureUserAsync(_factory, "h2@forma.test"); // same password
        var hashes = await Db.ListAsync<string>(_connection, "SELECT password_hash FROM users WHERE email IN ('h1@forma.test','h2@forma.test')");
        Assert.Equal(2, hashes.Count);
        Assert.NotEqual(hashes[0], hashes[1]); // a unique salt per password
        foreach (var hash in hashes)
        {
            Assert.DoesNotContain(Browser.TestPassword, hash);
            var bytes = Convert.FromBase64String(hash);
            Assert.Equal(0x01, bytes[0]);                                     // Identity v3 format
            Assert.Equal(2u, ReadUInt32(bytes, 1));                           // PRF = HMAC-SHA512
            Assert.Equal(210_000u, ReadUInt32(bytes, 5));                     // iteration count
            Assert.Equal(16u, ReadUInt32(bytes, 9));                          // 128-bit salt
        }
        static uint ReadUInt32(byte[] b, int i) => (uint)(b[i] << 24 | b[i + 1] << 16 | b[i + 2] << 8 | b[i + 3]);
    }

    [Fact]
    public async Task The_demo_accounts_exist_once_sign_in_normally_and_are_never_reset_by_a_restart()
    {
        using var browser = await _factory.AnonymousAsync(Ct);
        var demo = await browser.Http.GetFromJsonAsync<List<JsonElement>>("/api/auth/demo-accounts", Ct);
        Assert.Equal(["demo1@forma.example", "demo2@forma.example"], demo!.Select(d => d.GetProperty("email").GetString()));
        Assert.Equal(HttpStatusCode.OK, (await browser.LoginAsync("demo1@forma.example", "FormaDemo1!", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await browser.LoginAsync("demo2@forma.example", "FormaDemo2!", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.LoginAsync("demo1@forma.example", "FormaDemo2!", Ct)).StatusCode);
        var id = (await (await browser.Http.PostAsync("/api/conversations", null, Ct)).Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        var stamp = await Db.ScalarAsync<string>(_connection, "SELECT password_hash FROM users WHERE email = 'demo2@forma.example'");

        // A restart (and a second instance starting at the same time) seeds again: nothing is duplicated, reset or deleted.
        await using (var again = new ApiFactory(_connection))
        await using (var parallel = new ApiFactory(_connection))
        {
            _ = again.Services;
            _ = parallel.Services;
        }
        Assert.Equal(2L, await Db.ScalarAsync<long>(_connection, "SELECT count(*) FROM users WHERE email LIKE 'demo%@forma.example'"));
        Assert.Equal(stamp, await Db.ScalarAsync<string>(_connection, "SELECT password_hash FROM users WHERE email = 'demo2@forma.example'"));
        Assert.Equal(1L, await Db.ScalarAsync<long>(_connection, "SELECT count(*) FROM conversations WHERE id = $1", id));
        Assert.Equal(0L, await Db.ScalarAsync<long>(_connection, "SELECT count(*) FROM user_claims")); // no roles, no special rights
    }

    [Fact]
    public async Task Without_demo_mode_no_demo_account_is_listed_or_created()
    {
        var connection = await postgres.CreateDatabaseAsync($"t_nodemo_{Guid.NewGuid():N}"[..30]);
        await using var factory = new ApiFactory(connection, overrides: new Dictionary<string, string?> { ["DemoAccounts:Enabled"] = "false" });
        using var browser = await factory.AnonymousAsync(Ct);
        Assert.Empty((await browser.Http.GetFromJsonAsync<List<JsonElement>>("/api/auth/demo-accounts", Ct))!);
        Assert.Equal(0L, await Db.ScalarAsync<long>(connection, "SELECT count(*) FROM users"));
    }

    [Fact]
    public async Task Another_instance_and_a_restart_accept_the_same_cookie_through_the_shared_key_ring()
    {
        using var browser = await _factory.SignedInAsync(Ct);
        var cookie = $"forma_session={browser.Cookie("forma_session")!.Value}";

        async Task<HttpStatusCode> OnAsync(ApiFactory instance)
        {
            using var client = instance.CreateClient(new() { HandleCookies = false });
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/conversations");
            request.Headers.Add("Cookie", cookie);
            return (await client.SendAsync(request, Ct)).StatusCode;
        }

        await using (var second = new ApiFactory(_connection)) Assert.Equal(HttpStatusCode.OK, await OnAsync(second)); // scale-out
        await _factory.DisposeAsync();                                                                                 // the first instance stops
        _factory = new ApiFactory(_connection);                                                                        // restart
        Assert.Equal(HttpStatusCode.OK, await OnAsync(_factory));
        Assert.Equal(1L, await Db.ScalarAsync<long>(_connection, "SELECT count(*) FROM data_protection_keys"));        // one ring, in the database
    }

    [Fact]
    public async Task With_a_certificate_the_key_ring_is_encrypted_at_rest()
    {
        var connection = await postgres.CreateDatabaseAsync($"t_dpcert_{Guid.NewGuid():N}"[..30]);
        var settings = new Dictionary<string, string?> { ["DataProtection:KeyCertificate"] = TestCertificates.DataProtectionPfxBase64() };
        await using var factory = new ApiFactory(connection, overrides: settings);
        using var browser = await factory.SignedInAsync(Ct);
        var xml = await Db.ScalarAsync<string>(connection, "SELECT xml FROM data_protection_keys");
        Assert.Contains("EncryptedData", xml);
        Assert.DoesNotContain("<masterKey", xml, StringComparison.Ordinal); // only the certificate-encrypted secret is stored

        await using var restarted = new ApiFactory(connection, overrides: settings); // decrypts the stored ring with the same certificate
        using var client = restarted.CreateClient(new() { HandleCookies = false });
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/conversations");
        request.Headers.Add("Cookie", $"forma_session={browser.Cookie("forma_session")!.Value}");
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(request, Ct)).StatusCode);
    }

    [Fact]
    public async Task Sign_in_and_failures_never_log_the_password()
    {
        var logs = new CapturingLoggerProvider();
        await using var factory = new ApiFactory(_connection, extraLogger: logs);
        await Browser.EnsureUserAsync(factory, "log@forma.test");
        using var browser = await factory.AnonymousAsync(Ct);
        await browser.LoginAsync("log@forma.test", "Secret-Wr0ng-Value!", Ct);
        await browser.LoginAsync("log@forma.test", Browser.TestPassword, Ct);
        Assert.DoesNotContain(logs.Entries, e => e.Message.Contains("Secret-Wr0ng-Value!", StringComparison.Ordinal)
            || e.Message.Contains(Browser.TestPassword, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Identity_objects_never_leave_the_server()
    {
        using var browser = await _factory.SignedInAsync(Ct);
        foreach (var path in new[] { "/api/auth/me", "/api/conversations" })
        {
            var body = await browser.Http.GetStringAsync(path, Ct);
            foreach (var secret in new[] { "passwordHash", "securityStamp", "concurrencyStamp", "normalizedEmail", "userId" })
                Assert.DoesNotContain(secret, body, StringComparison.OrdinalIgnoreCase);
        }
    }
}
