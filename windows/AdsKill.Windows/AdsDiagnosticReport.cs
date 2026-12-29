using System.Text;
using System.Text.RegularExpressions;

namespace AdsKill.Windows;

public enum AdsDiagnosticEventKind
{
    HOSTS_CHECK_STARTED, HOSTS_READ_FAILED, HOSTS_DISABLED, HOSTS_INCOMPLETE,
    HOSTS_DNS_COMPLETED, HOSTS_CANCELLED, HOSTS_CHECK_FAILED
}

// Closed typed values only; no hostnames, raw exceptions, IPs or UI strings.
public sealed record AdsDiagnosticEvent(AdsDiagnosticEventKind Kind,
    int? Configured = null, int? Blocked = null, int? Bypassed = null, int? Unavailable = null)
{
    internal void Validate()
    {
        if (!Enum.IsDefined(Kind)) throw new ArgumentException("Invalid event");
        bool noDns = Blocked is null && Bypassed is null && Unavailable is null;
        switch (Kind)
        {
            case AdsDiagnosticEventKind.HOSTS_INCOMPLETE:
                if (Configured is >= 0 and <= 3 && noDns) return;
                break;
            case AdsDiagnosticEventKind.HOSTS_DNS_COMPLETED:
                if (Configured == 4 && Blocked is >= 0 and <= 4 &&
                    Bypassed is >= 0 and <= 4 && Unavailable is >= 0 and <= 4 &&
                    Blocked + Bypassed + Unavailable == 4) return;
                break;
            default:
                if (Configured is null && noDns) return;
                break;
        }
        throw new ArgumentException("Invalid diagnostic counts");
    }
}

public sealed class AdsDiagnosticReport
{
    public const int Capacity = 48;
    private readonly Queue<AdsDiagnosticEvent> _history = new();
    private readonly object _gate = new();

    public void Add(AdsDiagnosticEvent value)
    {
        ArgumentNullException.ThrowIfNull(value);
        value.Validate();
        lock (_gate)
        {
            _history.Enqueue(value);
            if (_history.Count > Capacity) _history.Dequeue();
        }
    }

    public string Export(string productVersion, Guid session)
    {
        // Release ProductVersion may include the source commit suffix. Never
        // serialize it or accept arbitrary build metadata as a version.
        if (productVersion is null || productVersion.Length > 90)
            throw new ArgumentException("Invalid report identity");
        var match = Regex.Match(productVersion,
            @"\A([0-9]{1,3}\.[0-9]{1,3}\.[0-9]{1,3}(?:-beta[0-9]{1,4})?)(?:\+[0-9a-f]{7,64})?\z",
            RegexOptions.CultureInvariant);
        var sessionId = session.ToString("D");
        if (!match.Success || !Regex.IsMatch(sessionId,
            @"\A[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}\z",
            RegexOptions.CultureInvariant))
            throw new ArgumentException("Invalid report identity");
        AdsDiagnosticEvent[] events;
        lock (_gate) { events = _history.ToArray(); }
        if (events.Length == 0) throw new InvalidOperationException("No diagnostic events");
        // Every interpolated value is validated above or is a closed enum;
        // append numeric values using invariant formatting.
        var json = new StringBuilder("{\"schema\":\"aivexus.adskill.diagnostics.report.v1\",")
            .Append("\"producer\":\"adskill\",\"platform\":\"windows\",\"version\":\"")
            .Append(match.Groups[1].Value).Append("\",\"session\":\"").Append(sessionId).Append("\",\"events\":[");
        for (int i = 0; i < events.Length; i++)
        {
            if (i > 0) json.Append(',');
            var e = events[i];
            json.Append(FormattableString.Invariant($"{{\"sequence\":{i + 1},\"event\":\"{e.Kind}\""));
            if (e.Configured is not null) json.Append(FormattableString.Invariant($",\"configured\":{e.Configured}"));
            if (e.Blocked is not null) json.Append(FormattableString.Invariant($",\"blocked\":{e.Blocked},\"bypassed\":{e.Bypassed},\"unavailable\":{e.Unavailable}"));
            json.Append('}');
        }
        return json.Append("]}\n").ToString();
    }
}
