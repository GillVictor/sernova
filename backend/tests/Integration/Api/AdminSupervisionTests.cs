using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace ServNova.Integration.Tests.Api;

/// <summary>Lot 8: verifications (EP-083 to EP-085), journal (EP-093), prestations (EP-126), users with their permissions (EP-079).</summary>
public sealed class AdminSupervisionTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private ApiHost _api = null!;

    public async Task InitializeAsync() => _api = await ApiHost.StartAsync(postgres);

    public async Task DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task A_reviewer_approves_an_identity_and_rejects_an_activity_document()
    {
        var provider = await _api.ProviderAsync();
        var client = _api.Authorized(provider);
        var identity = await RequestAsync(client, "Identite");
        _api.Clock.Advance(TimeSpan.FromSeconds(1)); // the queue is ordered by the time-based id (UUID v7)
        var activity = await RequestAsync(client, "Activite");

        var reviewer = await _api.SignUpAsync(displayName: "Admin Vérif");
        var admin = _api.Authorized(reviewer);
        await ProblemAssert.IsAsync(await admin.GetAsync("/api/v1/admin/verifications"), HttpStatusCode.Forbidden, "FORBIDDEN");
        await _api.GrantAsync(reviewer, "profiles.verify");

        var queue = (await (await admin.GetAsync("/api/v1/admin/verifications")).ReadAsync<JsonElement>()).GetProperty("items");
        Assert.Equal([identity, activity], queue.EnumerateArray().Select(v => v.GetProperty("id").GetString()).Where(id => id == identity || id == activity));
        var first = queue.EnumerateArray().First(v => v.GetProperty("id").GetString() == identity);
        Assert.Equal("N1", first.GetProperty("level").GetString());
        // The reviewer opens the document (signed link, EP-025).
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/v1/files/{first.GetProperty("fileId").GetString()}/url")).StatusCode);

        var approved = await (await admin.PostAsync($"/api/v1/admin/verifications/{identity}/approve", null)).ReadAsync<JsonElement>();
        Assert.Equal("Validee", approved.GetProperty("status").GetString());
        Assert.Equal("N2", approved.GetProperty("level").GetString());
        await ProblemAssert.IsAsync(await admin.PostAsync($"/api/v1/admin/verifications/{identity}/approve", null), HttpStatusCode.Conflict, "VERIFICATION_NOT_PENDING");

        _api.Clock.Advance(TimeSpan.FromSeconds(1)); // journal lines are ordered by their time-based id (UUID v7)
        await ProblemAssert.HasFieldErrorAsync(await admin.PostAsJsonAsync($"/api/v1/admin/verifications/{activity}/reject", new { reason = "" }), "reason", "REQUIRED");
        var rejected = await (await admin.PostAsJsonAsync($"/api/v1/admin/verifications/{activity}/reject", new { reason = "Document illisible" })).ReadAsync<JsonElement>();
        Assert.Equal("Rejetee", rejected.GetProperty("status").GetString());

        var mine = await (await client.GetAsync("/api/v1/providers/me/verifications")).ReadAsync<List<JsonElement>>();
        Assert.Contains(mine!, v => v.GetProperty("rejectionReason").GetString() == "Document illisible");
        var notes = (await (await client.GetAsync("/api/v1/notifications")).ReadAsync<JsonElement>()).GetProperty("items");
        Assert.Equal(2, notes.EnumerateArray().Count(n => n.GetProperty("type").GetString() == "ProfilVerifie"));
        Assert.DoesNotContain((await (await admin.GetAsync("/api/v1/admin/verifications")).ReadAsync<JsonElement>()).GetProperty("items").EnumerateArray(),
            v => v.GetProperty("id").GetString() == identity);
        var decided = (await (await admin.GetAsync("/api/v1/admin/verifications?status=Validee")).ReadAsync<JsonElement>()).GetProperty("items");
        Assert.Contains(decided.EnumerateArray(), v => v.GetProperty("id").GetString() == identity);

        // Both decisions are in the journal, with the reviewer's name; the journal is read only.
        var auditor = await _api.SignUpAsync();
        var journal = _api.Authorized(auditor);
        await ProblemAssert.IsAsync(await journal.GetAsync("/api/v1/admin/journal"), HttpStatusCode.Forbidden, "FORBIDDEN");
        await _api.GrantAsync(auditor, "journal.read");
        var lines = (await (await journal.GetAsync($"/api/v1/admin/journal?action=verifications.&actorId={reviewer.UserId}")).ReadAsync<JsonElement>())
            .GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(["verifications.reject", "verifications.approve"], lines.Select(l => l.GetProperty("action").GetString()));
        Assert.All(lines, l => Assert.Equal("Admin Vérif", l.GetProperty("actorName").GetString()));
        Assert.Equal("Document illisible", lines[0].GetProperty("details").GetProperty("reason").GetString());
        var page = await (await journal.GetAsync("/api/v1/admin/journal?limit=1&action=verifications.")).ReadAsync<JsonElement>();
        var next = await (await journal.GetAsync($"/api/v1/admin/journal?limit=1&action=verifications.&cursor={page.GetProperty("nextCursor").GetString()}"))
            .ReadAsync<JsonElement>();
        Assert.Equal("verifications.approve", next.GetProperty("items")[0].GetProperty("action").GetString());
        await ProblemAssert.HasFieldErrorAsync(await journal.GetAsync("/api/v1/admin/journal?cursor=nope"), "cursor", "INVALID");
    }

    [Fact]
    public async Task The_supervisor_lists_prestations_with_both_parties_and_the_users_show_their_permissions()
    {
        var provider = await _api.ProviderAsync();
        var supervisor = await _api.SignUpAsync(displayName: "Superviseur");
        var admin = _api.Authorized(supervisor);
        await ProblemAssert.IsAsync(await admin.GetAsync("/api/v1/admin/prestations"), HttpStatusCode.Forbidden, "FORBIDDEN");
        await _api.GrantAsync(supervisor, "prestations.supervise", "users.manage");

        var page = await (await admin.GetAsync("/api/v1/admin/prestations?status=EnCours")).ReadAsync<JsonElement>();
        Assert.Equal(JsonValueKind.Array, page.GetProperty("items").ValueKind);
        await ProblemAssert.HasFieldErrorAsync(await admin.GetAsync("/api/v1/admin/prestations?cursor=nope"), "cursor", "INVALID");

        var users = (await (await admin.GetAsync($"/api/v1/admin/users?q={Uri.EscapeDataString("Superviseur")}")).ReadAsync<JsonElement>()).GetProperty("items");
        var me = Assert.Single(users.EnumerateArray());
        Assert.Equal(["prestations.supervise", "users.manage"], me.GetProperty("permissions").EnumerateArray().Select(p => p.GetString()));
        var found = (await (await admin.GetAsync($"/api/v1/admin/users?q={Uri.EscapeDataString(provider.Phone)}")).ReadAsync<JsonElement>()).GetProperty("items");
        Assert.Equal(["Client", "Prestataire"], Assert.Single(found.EnumerateArray()).GetProperty("capacities").EnumerateArray().Select(c => c.GetString()));
    }

    private static async Task<string> RequestAsync(HttpClient client, string type)
    {
        var file = new ByteArrayContent([0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x34]); // %PDF-1.4
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        var upload = await client.PostAsync("/api/v1/files", new MultipartFormDataContent { { new StringContent("Verification"), "purpose" }, { file, "file", "piece.pdf" } });
        var fileId = (await upload.ReadAsync<JsonElement>()).GetProperty("fileId").GetString();
        var created = await client.PostAsJsonAsync("/api/v1/providers/me/verifications", new { type, fileId });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (await created.ReadAsync<JsonElement>()).GetProperty("id").GetString()!;
    }
}
