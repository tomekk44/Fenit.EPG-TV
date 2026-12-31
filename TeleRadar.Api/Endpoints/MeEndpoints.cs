using System.Security.Claims;
using TeleRadar.Api.Guides;
using TeleRadar.Data;
using TeleRadar.Data.Entities;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace TeleRadar.Api.Endpoints;

/// <summary>What belongs to the logged in user.</summary>
public static class MeEndpoints
{
    public static void MapMeEndpoints(this IEndpointRouteBuilder app)
    {
        var me = app.MapGroup("/api/me").RequireAuthorization();
        me.MapGet("/", (ClaimsPrincipal user) => new MeResponse(user.Identity!.Name!));

        var withGuide = me.MapGroup("").RequireGuide();

        withGuide.MapGet("/channels", async (ClaimsPrincipal user, AppDbContext db, GuideStore store) =>
            store.Current!.FindChannels(await ChannelIdsAsync(db, user)));

        withGuide.MapGet("/now", async (ClaimsPrincipal user, AppDbContext db, GuideStore store, TimeProvider clock) =>
        {
            var guide = store.Current!;
            return NowResponse.Create(guide, guide.FindChannels(await ChannelIdsAsync(db, user)), clock);
        });

        // Replaces the whole list. Its order is the order the user sees.
        withGuide.MapPut("/channels", async Task<Results<NoContent, ProblemHttpResult>> (
            string[] channelIds, ClaimsPrincipal user, AppDbContext db, GuideStore store) =>
        {
            var unknown = channelIds.Where(id => id is null || store.Current!.FindChannel(id) is null).ToArray();
            if (unknown.Length > 0)
            {
                return TypedResults.Problem($"There is no channel \"{unknown[0]}\".", statusCode: 400);
            }

            var userId = UserId(user);
            var wanted = channelIds.Distinct().ToArray();
            var saved = await db.UserChannels.Where(c => c.UserId == userId).ToDictionaryAsync(c => c.ChannelId);

            db.UserChannels.RemoveRange(saved.Values.Where(c => !wanted.Contains(c.ChannelId)));
            for (var position = 0; position < wanted.Length; position++)
            {
                if (saved.TryGetValue(wanted[position], out var channel)) channel.Position = position;
                else db.Add(new UserChannel { UserId = userId, ChannelId = wanted[position], Position = position });
            }
            await db.SaveChangesAsync();
            return TypedResults.NoContent();
        });
    }

    private static int UserId(ClaimsPrincipal user) => int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private static Task<string[]> ChannelIdsAsync(AppDbContext db, ClaimsPrincipal user)
    {
        var userId = UserId(user);
        return db.UserChannels.Where(c => c.UserId == userId).OrderBy(c => c.Position).Select(c => c.ChannelId).ToArrayAsync();
    }
}

public sealed record MeResponse(string Login);
