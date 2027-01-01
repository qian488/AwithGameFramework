using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace TrunkDuel.Server.TrunkDuel
{
    internal sealed record DuelProfileRequest(string Profile);

    internal static class DuelEndpointResults
    {
        internal static async Task<IResult> ExecuteAsync<T>(Func<Task<T>> action)
        {
            try { return Results.Ok(await action()); }
            catch (ArgumentException error) { return Results.BadRequest(new { error = error.Message }); }
            catch (InvalidOperationException error) { return Results.Conflict(new { error = error.Message }); }
            catch (IOException) { return Results.StatusCode(500); }
        }
    }
}
