using KarateClassLibrary.Contracts;
using KarateTournament.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace KarateTournament.Api.Data;

internal static class ParticipantReadModel
{
    internal static IQueryable<Participant> WithProfile(this IQueryable<Participant> participants) =>
        participants.AsNoTracking().Include(participant => participant.CategoryTypes);

    internal static ParticipantDto ToDto(Participant participant) => new(
        participant.Id,
        participant.FirstName,
        participant.LastName,
        participant.Age,
        participant.Club,
        participant.Belt,
        participant.Sex,
        participant.CategoryTypes.OrderBy(link => link.CategoryType).Select(link => link.CategoryType).ToArray());
}
