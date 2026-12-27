using System.Security.Cryptography;
using System.Text;
using HoopTacToe.Application.Abstractions.Persistence;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Application.Accounts;

/// <summary>
/// Recognizes banned e-mail addresses by a keyed hash (HMAC-SHA256). Plain hashes of e-mail addresses can be guessed
/// offline; without the key (<see cref="AccountOptions.BannedEmailKey"/>) these cannot.
/// </summary>
internal sealed class BannedEmails(IBanRepository bans, IOptions<AccountOptions> options)
{
    public Task<bool> IsBannedAsync(string email, CancellationToken cancellationToken = default) =>
        bans.ExistsAsync(Hash(email), cancellationToken);

    /// <summary>Upper and lower case count as the same address, like in the user store.</summary>
    public string Hash(string email)
    {
        var key = Encoding.UTF8.GetBytes(options.Value.BannedEmailKey
            ?? throw new InvalidOperationException("Accounts:BannedEmailKey is not configured."));
        return Convert.ToHexString(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(email.Trim().ToUpperInvariant())));
    }
}
