using System.Net;
using System.Text.Json;
using Contracting.Domain.Entities.master;
using Contracting.Infrustructure.Inteface.business;
using Contracting.Shared.Constants;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static Contracting.IntegrationTests.World;

namespace Contracting.IntegrationTests;

/// <summary>
/// The requester does not decide when an internal request is done. Whoever handles it sets the start
/// date and duration afterwards, however it reached them.
/// </summary>
public class InternalRequestScheduleTests : IClassFixture<World>
{
    private readonly World _w;
    public InternalRequestScheduleTests(World world) => _w = world;

    private static readonly DateTime Start = new(2027, 1, 10);

    private static Task<HttpResponseMessage> Act(User by, Guid id, params (string Key, string Value)[] fields)
    {
        var form = new MultipartFormDataContent();
        foreach (var (key, value) in fields) form.Add(new StringContent(value), key);
        return by.Http.PostAsync($"api/EngineerRequest/{id}/action", form);
    }

    private static async Task Ok(Task<HttpResponseMessage> call)
    {
        var response = await call;
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    }

    private async Task Is(Guid id, string status, DateTime? start, int duration, DateTime? end)
    {
        var r = await _w.App.WithDb(db => db.EngineerRequests.AsNoTracking().FirstAsync(x => x.Id == id));
        Assert.Equal((_w.Statuses[status], start, duration, end), (r.StatusId, r.startDate, r.timeDuration, r.endDate));
    }

    [Fact]
    public async Task Dates_sent_on_create_are_ignored_and_do_not_fail_it()
    {
        foreach (var fields in new[]
                 {
                     new[] { ("startDate", "2027-01-10"), ("timeDuration", "5"), ("endDate", "2027-01-15") },
                     new[] { ("startDate", "2027-01-10") }, new[] { ("timeDuration", "0") }
                 })
        {
            var form = new MultipartFormDataContent
            {
                { new StringContent(_w.Beta.ToString()), "DepartmentId" }, { new StringContent("t"), "RequestTitle" },
                { new StringContent("d"), "Descreption" }
            };
            foreach (var (key, value) in fields) form.Add(new StringContent(value), key);
            var response = await _w.GammaOffice.Http.PostAsync("api/EngineerRequest/internal", form);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            var body = await response.Json();
            Assert.Equal(JsonValueKind.Null, body.GetProperty("startDate").ValueKind);
            await Is(body.GetProperty("id").GetGuid(), MasterStatusCodes.New, null, 0, null);
        }
    }

    [Theory]
    [InlineData("create")]
    [InlineData("action")]
    [InlineData("reassign")]
    [InlineData("self")]
    public async Task Handler_sets_the_schedule_however_the_request_reached_them(string how)
    {
        var handler = how == "self" ? _w.BetaLead : _w.BetaSite;
        var id = await _w.Raise(_w.GammaOffice, InternalKind, _w.Beta, how == "create" ? handler.EngineerId : null);
        if (how == "action")   // exactly what the web's Assign form sends
            await Ok(Act(_w.BetaLead, id, ("statusId", _w.Statuses[MasterStatusCodes.New].ToString()),
                ("assignToId", handler.EngineerId.ToString()), ("timeDuration", "0"), ("startDate", "")));
        if (how == "reassign") await Ok(_w.Reassign(_w.BetaLead, InternalKind, id, handler.EngineerId));
        if (how == "self") await Ok(_w.AssignToMe(handler, InternalKind, id));

        Assert.Equal(handler.EngineerId, await _w.AssigneeOf(InternalKind, id));
        await Is(id, MasterStatusCodes.New, null, 0, null);

        await Ok(Act(handler, id, ("startDate", "2027-01-10"), ("timeDuration", "5")));
        await Is(id, MasterStatusCodes.InProgress, Start, 5, Start.AddDays(5));
    }

    [Fact]
    public async Task Lead_can_assign_and_set_the_schedule_in_one_step()
    {
        var id = await _w.Raise(_w.GammaOffice, InternalKind, _w.Beta);
        await Ok(Act(_w.BetaLead, id, ("assignToId", _w.BetaSite.EngineerId.ToString()), ("startDate", "2027-01-10"), ("timeDuration", "3")));
        Assert.Equal(_w.BetaSite.EngineerId, await _w.AssigneeOf(InternalKind, id));
        await Is(id, MasterStatusCodes.InProgress, Start, 3, Start.AddDays(3));
    }

    [Fact]
    public async Task Member_of_a_leaderless_department_takes_it_and_schedules_it()
    {
        var id = await _w.Raise(_w.BetaOffice, InternalKind, _w.Gamma);
        await Ok(Act(_w.GammaOffice, id, ("startDate", "2027-01-10"), ("timeDuration", "2")));
        Assert.Equal(_w.GammaOffice.EngineerId, await _w.AssigneeOf(InternalKind, id));
        await Is(id, MasterStatusCodes.InProgress, Start, 2, Start.AddDays(2));
    }

    [Fact]
    public async Task Requester_cannot_set_the_schedule()
    {
        var id = await _w.Raise(_w.GammaOffice, InternalKind, _w.Beta, _w.BetaSite.EngineerId);
        var response = await Act(_w.GammaOffice, id, ("startDate", "2027-01-10"), ("timeDuration", "5"));
        Assert.False(response.IsSuccessStatusCode);
        await Is(id, MasterStatusCodes.New, null, 0, null);
    }

    [Fact]
    public async Task Later_actions_keep_or_change_the_schedule_but_never_lose_the_end_date()
    {
        var id = await _w.Raise(_w.GammaOffice, InternalKind, _w.Beta, _w.BetaSite.EngineerId);
        // The client's own end date (working days) wins over ours.
        await Ok(Act(_w.BetaSite, id, ("startDate", "2027-01-10"), ("timeDuration", "5"), ("endDate", "2027-01-17")));
        await Is(id, MasterStatusCodes.InProgress, Start, 5, new DateTime(2027, 1, 17));

        await Ok(Act(_w.BetaSite, id, ("timeDuration", "0")));
        await Ok(Act(_w.BetaSite, id, ("startDate", "2027-01-10T00:00:00"), ("timeDuration", "5"), ("endDate", "2027-01-17T00:00:00")));
        await Ok(Act(_w.BetaSite, id, ("timeDuration", "5")));
        await Is(id, MasterStatusCodes.InProgress, Start, 5, new DateTime(2027, 1, 17));

        await Ok(Act(_w.BetaSite, id, ("timeDuration", "8")));
        await Is(id, MasterStatusCodes.InProgress, Start, 8, Start.AddDays(8));
    }

    [Theory]
    [InlineData(null, "5")]
    [InlineData("2027-01-10", "-1")]
    [InlineData("2027-01-10", "3651")]
    public async Task Unusable_schedule_is_refused_and_nothing_is_saved(string? start, string duration)
    {
        var id = await _w.Raise(_w.GammaOffice, InternalKind, _w.Beta);
        var fields = new List<(string, string)> { ("assignToId", _w.BetaSite.EngineerId.ToString()), ("timeDuration", duration) };
        if (start is not null) fields.Add(("startDate", start));
        var response = await Act(_w.BetaLead, id, fields.ToArray());
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.BadRequest, body);
        Assert.Contains("uration", body);
        Assert.Null(await _w.AssigneeOf(InternalKind, id));
        await Is(id, MasterStatusCodes.New, null, 0, null);
    }

    [Fact]
    public async Task Other_requests_still_start_when_the_lead_assigns_them()
    {
        var id = await _w.Raise(_w.Outsider, EngineerKind, _w.Beta);
        await Ok(Act(_w.BetaLead, id, ("assignToId", _w.BetaSite.EngineerId.ToString()), ("timeDuration", "0")));
        await Is(id, MasterStatusCodes.InProgress, null, 0, null);
    }

    [Fact]
    public async Task Hourly_job_leaves_an_assigned_request_without_a_schedule_alone()
    {
        var id = await _w.Raise(_w.GammaOffice, InternalKind, _w.Beta, _w.BetaSite.EngineerId);
        using (var scope = _w.App.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<IEngineerRequestService>().ProcessScheduledStatusUpdatesAsync();
        await Is(id, MasterStatusCodes.New, null, 0, null);
    }
}
