using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Xibalbalabs.Peek.Events;

/// <summary>Builds <see cref="ExceptionEvent"/> values from live exceptions.</summary>
public static class ExceptionEventFactory
{
    private const int MaxInnerDepth = 5;

    private static readonly string[] FrameworkPrefixes = ["System.", "Microsoft.", "netstandard", "mscorlib", "WindowsBase"];

    private static readonly HashSet<string> PeekAssemblies = new(StringComparer.Ordinal)
    {
        "Xibalbalabs.Peek.Core",
        "Xibalbalabs.Peek.AspNetCore",
        "Xibalbalabs.Peek.EntityFrameworkCore",
        "Xibalbalabs.Peek.Dashboard",
    };

    private static readonly Regex StateMachine = new(@"^<(?<name>.+)>d__\d+$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    private static readonly Regex Lambda = new(@"^<(?<name>.+)>b__\d+(_\d+)?$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>
    /// Captures <paramref name="exception"/> with a parsed stack trace, a grouping fingerprint and its
    /// inner exceptions (up to a small depth).
    /// </summary>
    /// <param name="exception">The exception to capture.</param>
    /// <param name="sessionId">The session the event belongs to.</param>
    public static ExceptionEvent Create(Exception exception, Guid sessionId)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return Create(exception, sessionId, depth: 0);
    }

    private static ExceptionEvent Create(Exception exception, Guid sessionId, int depth)
    {
        var frames = ParseFrames(exception);
        var inner = exception.InnerException is { } innerException && depth < MaxInnerDepth
            ? Create(innerException, sessionId, depth + 1)
            : null;

        return new ExceptionEvent
        {
            SessionId = sessionId,
            ExceptionType = exception.GetType().FullName ?? exception.GetType().Name,
            Message = exception.Message,
            StackFrames = frames,
            Fingerprint = Fingerprint(exception, frames),
            InnerException = inner,
        };
    }

    private static List<StackFrameInfo> ParseFrames(Exception exception)
    {
        var result = new List<StackFrameInfo>();
        foreach (var frame in new StackTrace(exception, fNeedFileInfo: true).GetFrames())
        {
            var method = frame.GetMethod();
            if (method is null || IsHidden(method))
            {
                continue;
            }

            var line = frame.GetFileLineNumber();
            result.Add(new StackFrameInfo(
                FormatMethod(method),
                frame.GetFileName(),
                line > 0 ? line : null,
                IsApplicationCode(method)));
        }

        return result;
    }

    private static bool IsHidden(MethodBase method) =>
        method.IsDefined(typeof(StackTraceHiddenAttribute), inherit: false)
        || method.DeclaringType?.IsDefined(typeof(StackTraceHiddenAttribute), inherit: false) == true;

    private static bool IsApplicationCode(MethodBase method)
    {
        var assembly = method.DeclaringType?.Assembly.GetName().Name;
        if (string.IsNullOrEmpty(assembly) || PeekAssemblies.Contains(assembly))
        {
            return false;
        }

        foreach (var prefix in FrameworkPrefixes)
        {
            if (assembly.StartsWith(prefix, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private static string FormatMethod(MethodBase method)
    {
        var type = method.DeclaringType;
        var name = method.Name;

        if (type is not null && IsCompilerGenerated(type))
        {
            var stateMachine = StateMachine.Match(type.Name);
            if (stateMachine.Success && name == "MoveNext")
            {
                name = stateMachine.Groups["name"].Value;
            }

            while (type is not null && IsCompilerGenerated(type))
            {
                type = type.DeclaringType;
            }
        }

        var lambda = Lambda.Match(name);
        if (lambda.Success)
        {
            name = $"{lambda.Groups["name"].Value} (lambda)";
        }

        var typeName = type?.FullName?.Replace('+', '.');
        return typeName is null ? name : $"{typeName}.{name}";
    }

    private static bool IsCompilerGenerated(Type type) => type.Name.StartsWith('<');

    private static string Fingerprint(Exception exception, List<StackFrameInfo> frames)
    {
        var top = frames.FirstOrDefault(f => f.IsApplicationCode) ?? frames.FirstOrDefault();
        var text = $"{exception.GetType().FullName}|{top?.Method}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16].ToLowerInvariant();
    }
}
