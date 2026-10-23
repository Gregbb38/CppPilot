using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace CppPilot.Cloud;

public enum SignInState
{
    Pending,
    Approved,
    Expired
}

// Signs Visual Studio in through the browser, like a device authorization: CppPilot starts a
// session and polls it with a secret it never shows; the browser page sends a one-time link to
// the email address; opening that link approves the session for that address. The short user
// code is shown both in Visual Studio and on the pages, so that a link someone else started is
// recognized. Sessions live in memory: a restart only cancels sign-ins in progress.
public sealed class SignInStore
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);
    private const int MaximumEmailsPerSession = 3;
    private static readonly TimeSpan EmailInterval = TimeSpan.FromSeconds(60);
    private readonly ConcurrentDictionary<string, Session> sessionsBySecret = new();
    private readonly ConcurrentDictionary<string, string> secretsByPublicId = new();
    private readonly ConcurrentDictionary<string, Link> links = new();
    private readonly ConcurrentDictionary<string, DateTimeOffset> lastEmailByAddress = new();
    private readonly ConcurrentDictionary<string, Ticket> checkoutTickets = new();

    public (string Secret, string PublicId, string UserCode) Start(DateTimeOffset now)
    {
        RemoveExpired(now);
        var secret = RandomToken();
        var session = new Session(RandomToken(), CreateUserCode(), now);
        sessionsBySecret[AccountStore.Hash(secret)] = session;
        secretsByPublicId[session.PublicId] = AccountStore.Hash(secret);
        return (secret, session.PublicId, session.UserCode);
    }

    public string? GetUserCode(string publicId, DateTimeOffset now) =>
        FindByPublicId(publicId, now)?.UserCode;

    // Returns the one-time link token to email, or null when the session is unknown, expired,
    // or when too many emails were requested.
    public string? RequestLink(string publicId, string email, DateTimeOffset now)
    {
        var session = FindByPublicId(publicId, now);
        var address = AccountStore.NormalizeEmail(email);
        if (session == null || session.Emails >= MaximumEmailsPerSession
            || (lastEmailByAddress.TryGetValue(address, out var last) && now - last < EmailInterval))
        {
            return null;
        }
        session.Emails++;
        lastEmailByAddress[address] = now;
        var token = RandomToken();
        links[AccountStore.Hash(token)] = new Link(publicId, address);
        return token;
    }

    public (string Email, string UserCode)? PeekLink(string linkToken, DateTimeOffset now)
    {
        if (!links.TryGetValue(AccountStore.Hash(linkToken), out var link))
        {
            return null;
        }
        var session = FindByPublicId(link.PublicId, now);
        return session == null || session.ApprovedEmail != null ? null : (link.Email, session.UserCode);
    }

    // Confirming the emailed link approves the session for that address, once.
    public (string Email, string UserCode)? Confirm(string linkToken, DateTimeOffset now)
    {
        if (!links.TryRemove(AccountStore.Hash(linkToken), out var link))
        {
            return null;
        }
        var session = FindByPublicId(link.PublicId, now);
        if (session == null || session.ApprovedEmail != null)
        {
            return null;
        }
        session.ApprovedEmail = link.Email;
        return (link.Email, session.UserCode);
    }

    // An approved session is consumed by the poll that reports it, so its token is issued once.
    public (SignInState State, string? Email) Poll(string secret, DateTimeOffset now)
    {
        var key = AccountStore.Hash(secret);
        if (!sessionsBySecret.TryGetValue(key, out var session) || now - session.CreatedAt > Lifetime)
        {
            return (SignInState.Expired, null);
        }
        if (session.ApprovedEmail == null)
        {
            return (SignInState.Pending, null);
        }
        sessionsBySecret.TryRemove(key, out _);
        secretsByPublicId.TryRemove(session.PublicId, out _);
        return (SignInState.Approved, session.ApprovedEmail);
    }

    // The checkout page is opened from Visual Studio, which holds the account token; the page
    // receives this short-lived ticket instead, so that the token never appears in a URL.
    public string CreateCheckoutTicket(string accountId, DateTimeOffset now)
    {
        RemoveExpired(now);
        var ticket = RandomToken();
        checkoutTickets[AccountStore.Hash(ticket)] = new Ticket(accountId, now);
        return ticket;
    }

    public string? FindCheckoutAccount(string ticket, DateTimeOffset now) =>
        checkoutTickets.TryGetValue(AccountStore.Hash(ticket), out var value) && now - value.CreatedAt <= Lifetime
            ? value.AccountId
            : null;

    private Session? FindByPublicId(string publicId, DateTimeOffset now) =>
        secretsByPublicId.TryGetValue(publicId, out var key)
            && sessionsBySecret.TryGetValue(key, out var session)
            && now - session.CreatedAt <= Lifetime
                ? session
                : null;

    private void RemoveExpired(DateTimeOffset now)
    {
        foreach (var pair in sessionsBySecret.Where(pair => now - pair.Value.CreatedAt > Lifetime).ToArray())
        {
            sessionsBySecret.TryRemove(pair.Key, out _);
            secretsByPublicId.TryRemove(pair.Value.PublicId, out _);
        }
        foreach (var pair in links.Where(pair => !secretsByPublicId.ContainsKey(pair.Value.PublicId)).ToArray())
        {
            links.TryRemove(pair.Key, out _);
        }
        foreach (var pair in checkoutTickets.Where(pair => now - pair.Value.CreatedAt > Lifetime).ToArray())
        {
            checkoutTickets.TryRemove(pair.Key, out _);
        }
        foreach (var pair in lastEmailByAddress.Where(pair => now - pair.Value > EmailInterval).ToArray())
        {
            lastEmailByAddress.TryRemove(pair.Key, out _);
        }
    }

    private static string RandomToken() =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();

    // Eight letters without vowels or look-alikes, shown as XXXX-XXXX.
    private static string CreateUserCode()
    {
        const string alphabet = "BCDFGHJKLMNPQRSTVWXZ";
        var code = new char[9];
        for (var index = 0; index < code.Length; index++)
        {
            code[index] = index == 4 ? '-' : alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
        }
        return new string(code);
    }

    private sealed class Session
    {
        public Session(string publicId, string userCode, DateTimeOffset createdAt)
        {
            PublicId = publicId;
            UserCode = userCode;
            CreatedAt = createdAt;
        }

        public string PublicId { get; }
        public string UserCode { get; }
        public DateTimeOffset CreatedAt { get; }
        public int Emails { get; set; }
        public string? ApprovedEmail { get; set; }
    }

    private sealed record Link(string PublicId, string Email);

    private sealed record Ticket(string AccountId, DateTimeOffset CreatedAt);
}
