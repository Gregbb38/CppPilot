using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace CppPilot.Cloud;

public enum SignInState
{
    Pending,
    Approved,
    Expired
}

public enum WebLinkPurpose
{
    SignIn,
    ChangeEmail
}

public sealed record WebLink(WebLinkPurpose Purpose, string Email, string? AccountId);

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
    private readonly ConcurrentDictionary<string, Session> confirmationReceipts = new();
    private readonly ConcurrentDictionary<string, DateTimeOffset> lastEmailByAddress = new();
    private readonly ConcurrentDictionary<string, Ticket> checkoutTickets = new();
    private readonly ConcurrentDictionary<string, TimedWebLink> webLinks = new();
    private readonly ConcurrentDictionary<string, WebSession> webSessions = new();

    public (string Secret, string PublicId, string UserCode) Start(DateTimeOffset now, string deviceName = "")
    {
        RemoveExpired(now);
        var secret = RandomToken();
        var session = new Session(RandomToken(), CreateUserCode(), now, deviceName);
        sessionsBySecret[AccountStore.Hash(secret)] = session;
        secretsByPublicId[session.PublicId] = AccountStore.Hash(secret);
        return (secret, session.PublicId, session.UserCode);
    }

    public string? GetUserCode(string publicId, DateTimeOffset now) =>
        FindByPublicId(publicId, now)?.UserCode;

    public DateTimeOffset? GetExpiresAt(string publicId, DateTimeOffset now) =>
        FindByPublicId(publicId, now)?.CreatedAt + Lifetime;

    // Returns the one-time link token to email, or null when the session is unknown, expired,
    // or when too many emails were requested.
    public string? RequestLink(string publicId, string email, DateTimeOffset now)
    {
        var session = FindByPublicId(publicId, now);
        var address = AccountStore.NormalizeEmail(email);
        if (session == null || session.Emails >= MaximumEmailsPerSession || !TryRecordEmail(address, now))
        {
            return null;
        }
        session.Emails++;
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
        if (session == null)
        {
            return null;
        }
        lock (session)
        {
            if (session.ApprovedEmail != null)
            {
                return null;
            }
            session.ApprovedEmail = link.Email;
            confirmationReceipts[AccountStore.Hash(linkToken)] = session;
        }
        return (link.Email, session.UserCode);
    }

    // The consumed email link can only read a status, never obtain the installation token.
    public string ConfirmationStatus(string receipt, DateTimeOffset now)
    {
        if (!confirmationReceipts.TryGetValue(AccountStore.Hash(receipt), out var session)
            || now - session.CreatedAt > Lifetime)
        {
            return "expired";
        }
        lock (session)
        {
            return session.Completed ? "completed" : "waiting";
        }
    }

    // Called only after the account token was successfully issued by the poll endpoint.
    public void Complete(string secret)
    {
        if (sessionsBySecret.TryGetValue(AccountStore.Hash(secret), out var session))
        {
            lock (session)
            {
                if (session.Claimed)
                {
                    session.Completed = true;
                }
            }
        }
    }

    // An approved session is claimed once. Keep its receipt until expiry for browser status.
    public (SignInState State, string? Email, string DeviceName) Poll(string secret, DateTimeOffset now)
    {
        var key = AccountStore.Hash(secret);
        if (!sessionsBySecret.TryGetValue(key, out var session) || now - session.CreatedAt > Lifetime)
        {
            return (SignInState.Expired, null, string.Empty);
        }
        lock (session)
        {
            if (session.Claimed)
            {
                return (SignInState.Expired, null, string.Empty);
            }
            if (session.ApprovedEmail == null)
            {
                return (SignInState.Pending, null, session.DeviceName);
            }
            session.Claimed = true;
            secretsByPublicId.TryRemove(session.PublicId, out _);
            return (SignInState.Approved, session.ApprovedEmail, session.DeviceName);
        }
    }

    // The account page signs in with an emailed link too, and an email change is confirmed
    // by a link sent to the new address. Opening a link only shows a confirmation; the link
    // is consumed when that confirmation is submitted.
    public string? RequestWebLink(WebLinkPurpose purpose, string email, string? accountId, DateTimeOffset now)
    {
        RemoveExpired(now);
        var address = AccountStore.NormalizeEmail(email);
        if (!TryRecordEmail(address, now))
        {
            return null;
        }
        var token = RandomToken();
        webLinks[AccountStore.Hash(token)] = new TimedWebLink(new WebLink(purpose, address, accountId), now);
        return token;
    }

    public WebLink? PeekWebLink(string token, DateTimeOffset now) =>
        webLinks.TryGetValue(AccountStore.Hash(token), out var link) && now - link.CreatedAt <= Lifetime
            ? link.Link
            : null;

    public WebLink? ConsumeWebLink(string token, DateTimeOffset now) =>
        webLinks.TryRemove(AccountStore.Hash(token), out var link) && now - link.CreatedAt <= Lifetime
            ? link.Link
            : null;

    // A browser session of the account page: an HttpOnly cookie, and a separate value that
    // every form posts back, so that another site cannot submit a form on the user's behalf.
    public (string Cookie, string FormToken) StartWebSession(string accountId, DateTimeOffset now)
    {
        RemoveExpired(now);
        var cookie = RandomToken();
        var formToken = RandomToken();
        webSessions[AccountStore.Hash(cookie)] = new WebSession(accountId, formToken, now);
        return (cookie, formToken);
    }

    public (string AccountId, string FormToken)? FindWebSession(string? cookie, DateTimeOffset now) =>
        !string.IsNullOrEmpty(cookie)
            && webSessions.TryGetValue(AccountStore.Hash(cookie), out var session)
            && now - session.CreatedAt <= WebSessionLifetime
                ? (session.AccountId, session.FormToken)
                : null;

    public void EndWebSession(string? cookie)
    {
        if (!string.IsNullOrEmpty(cookie))
        {
            webSessions.TryRemove(AccountStore.Hash(cookie), out _);
        }
    }

    public void EndAccountSessions(string accountId)
    {
        foreach (var pair in webSessions.Where(pair => pair.Value.AccountId == accountId).ToArray())
        {
            webSessions.TryRemove(pair.Key, out _);
        }
    }

    public static readonly TimeSpan WebSessionLifetime = TimeSpan.FromHours(1);

    private bool TryRecordEmail(string address, DateTimeOffset now)
    {
        if (lastEmailByAddress.TryGetValue(address, out var last) && now - last < EmailInterval)
        {
            return false;
        }
        lastEmailByAddress[address] = now;
        return true;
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
        foreach (var pair in confirmationReceipts.Where(pair => now - pair.Value.CreatedAt > Lifetime).ToArray())
        {
            confirmationReceipts.TryRemove(pair.Key, out _);
        }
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
        foreach (var pair in webLinks.Where(pair => now - pair.Value.CreatedAt > Lifetime).ToArray())
        {
            webLinks.TryRemove(pair.Key, out _);
        }
        foreach (var pair in webSessions.Where(pair => now - pair.Value.CreatedAt > WebSessionLifetime).ToArray())
        {
            webSessions.TryRemove(pair.Key, out _);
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
        public Session(string publicId, string userCode, DateTimeOffset createdAt, string deviceName)
        {
            PublicId = publicId;
            UserCode = userCode;
            CreatedAt = createdAt;
            DeviceName = deviceName;
        }

        public string PublicId { get; }
        public string UserCode { get; }
        public DateTimeOffset CreatedAt { get; }
        public string DeviceName { get; }
        public int Emails { get; set; }
        public string? ApprovedEmail { get; set; }
        public bool Claimed { get; set; }
        public bool Completed { get; set; }
    }

    private sealed record Link(string PublicId, string Email);

    private sealed record Ticket(string AccountId, DateTimeOffset CreatedAt);

    private sealed record TimedWebLink(WebLink Link, DateTimeOffset CreatedAt);

    private sealed record WebSession(string AccountId, string FormToken, DateTimeOffset CreatedAt);
}
