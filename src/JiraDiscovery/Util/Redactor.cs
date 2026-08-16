using System.Text.RegularExpressions;

namespace JiraDiscovery.Util;

/// <summary>
/// Masks secrets and personal data before ANY text reaches a report file or the console.
///
/// This is not theoretical: the sample dataset contains at least one raw JWT pasted into a
/// public comment, plus customer phone numbers, staff e-mail addresses and internal URLs.
/// Reports are meant to be shared and reviewed, so every quoted string goes through here.
///
/// The masking is deliberately aggressive. Over-masking a report costs nothing for discovery;
/// leaking a live token costs a lot.
/// </summary>
public static partial class Redactor
{
    private const RegexOptions Opts = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    // JWT — three dot-separated base64url segments starting with the standard header prefix.
    [GeneratedRegex(@"eyJ[A-Za-z0-9_\-]{8,}\.[A-Za-z0-9_\-]{8,}(?:\.[A-Za-z0-9_\-]+)?", Opts)]
    private static partial Regex JwtRx();

    // key: value / key = value for anything credential-shaped.
    [GeneratedRegex(@"(?<k>mật\s*khẩu|password|pass|pwd|\bmk\b|token|api[_\-\s]?key|secret|bearer|authorization)\s*[:=]\s*(?<v>\S+)", Opts)]
    private static partial Regex CredentialPairRx();

    // UltraViewer / TeamViewer session IDs are usually a bare number right after the tool name.
    [GeneratedRegex(@"(?<k>ultra\s*viewer|ultraviewer|team\s*viewer|teamviewer)\s*[:\-]?\s*(?<v>[\d\s]{6,})", Opts)]
    private static partial Regex RemoteToolIdRx();

    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}", Opts)]
    private static partial Regex EmailRx();

    // Vietnamese phone / tax-code shaped runs of 9-11 digits starting with 0.
    [GeneratedRegex(@"(?<![\d\w])0\d{8,10}(?![\d\w])", Opts)]
    private static partial Regex PhoneRx();

    // Internal hostnames and any URL with credentials or long opaque paths.
    [GeneratedRegex(@"https?://[^\s\|\]\)]+", Opts)]
    private static partial Regex UrlRx();

    /// <summary>Hosts that are safe to keep readable in a report (the Jira instance itself).</summary>
    private static readonly string[] AllowedUrlHosts = ["jira.ezcloudhotel.com"];

    public static string Mask(string? input)
    {
        if (string.IsNullOrEmpty(input)) return input ?? string.Empty;

        var s = input;

        // Order matters — most specific first, so a JWT is not first mangled by the URL rule.
        s = JwtRx().Replace(s, "[JWT_REDACTED]");
        s = CredentialPairRx().Replace(s, m => $"{m.Groups["k"].Value}: [REDACTED]");
        s = RemoteToolIdRx().Replace(s, m => $"{m.Groups["k"].Value}: [REDACTED]");
        s = UrlRx().Replace(s, MaskUrl);
        s = EmailRx().Replace(s, m => MaskEmail(m.Value));
        s = PhoneRx().Replace(s, m => MaskPhone(m.Value));

        return s;
    }

    private static string MaskUrl(Match m)
    {
        var url = m.Value;
        foreach (var host in AllowedUrlHosts)
            if (url.Contains(host, StringComparison.OrdinalIgnoreCase))
                return url;

        if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return $"{uri.Scheme}://{uri.Host}/[PATH_REDACTED]";

        return "[URL_REDACTED]";
    }

    private static string MaskEmail(string email)
    {
        var at = email.IndexOf('@');
        if (at <= 0) return "[EMAIL_REDACTED]";
        var local = email[..at];
        var domain = email[(at + 1)..];
        var head = local.Length > 0 ? local[0].ToString() : "?";
        return $"{head}***@{domain}";
    }

    private static string MaskPhone(string digits)
    {
        if (digits.Length < 6) return "[NUMBER_REDACTED]";
        return $"{digits[..2]}{new string('*', digits.Length - 4)}{digits[^2..]}";
    }

    /// <summary>True when the raw text looks like it contains a credential worth flagging as a finding.</summary>
    public static bool ContainsLikelySecret(string? input)
    {
        if (string.IsNullOrEmpty(input)) return false;
        return JwtRx().IsMatch(input)
            || CredentialPairRx().IsMatch(input)
            || RemoteToolIdRx().IsMatch(input);
    }

    /// <summary>Names the kinds of secret detected, for reporting without echoing the value.</summary>
    public static IReadOnlyList<string> SecretKinds(string? input)
    {
        if (string.IsNullOrEmpty(input)) return [];
        var kinds = new List<string>();
        if (JwtRx().IsMatch(input)) kinds.Add("JWT/bearer token");
        if (CredentialPairRx().IsMatch(input)) kinds.Add("credential key:value");
        if (RemoteToolIdRx().IsMatch(input)) kinds.Add("remote-support session id");
        return kinds;
    }
}
