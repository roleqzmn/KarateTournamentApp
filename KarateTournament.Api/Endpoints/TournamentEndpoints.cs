using System.Data;
using KarateClassLibrary.Contracts;
using KarateTournament.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace KarateTournament.Api.Endpoints;

public static class TournamentEndpoints
{
    public static IEndpointRouteBuilder MapTournamentEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/tournament", GetTournamentSnapshot)
            .WithName("GetTournamentSnapshot");

        return endpoints;
    }

    private static async Task<IResult> GetTournamentSnapshot(
        int? categoryId,
        TournamentDbContext dbContext,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.RepeatableRead,
            cancellationToken);

        var categoryQuery = dbContext.Categories.WithDetails();
        if (categoryId is int id)
            categoryQuery = categoryQuery.Where(category => category.Id == id);
        var categories = (await categoryQuery
            .OrderBy(category => category.Id)
            .ToListAsync(cancellationToken)).Select(CategoryReadModel.ToDto).ToArray();

        var participantQuery = dbContext.Participants.WithProfile();
        if (categoryId.HasValue)
        {
            if (categories.Length == 0)
                return Results.NotFound();
            var category = categories[0];
            var participantIds = category.ParticipantIds
                .Concat(category.Teams.SelectMany(team => team.MemberParticipantIds))
                .Concat(category.FinalResults.Select(result => result.ParticipantId))
                .Distinct().ToArray();
            participantQuery = participantQuery.Where(participant => participantIds.Contains(participant.Id));
        }

        var participants = await participantQuery.OrderBy(participant => participant.Id).ToListAsync(cancellationToken);
        var snapshot = new TournamentSnapshotDto(participants.Select(ParticipantReadModel.ToDto).ToArray(), categories);

        await transaction.CommitAsync(cancellationToken);
        return Results.Ok(snapshot);
    }
}
