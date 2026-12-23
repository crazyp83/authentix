using Authentix.Core.Backends;

namespace Authentix.Core.Launch;

public sealed record LaunchPlan(
    BackendDescriptor Backend,
    string FileName,
    IReadOnlyList<string> Arguments,
    string WorkingDirectory,
    IReadOnlyDictionary<string, string> Environment,
    IReadOnlyList<string> Warnings);
