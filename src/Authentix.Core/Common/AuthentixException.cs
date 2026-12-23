namespace Authentix.Core.Common;

/// <summary>An expected failure whose message is written for the person using the app.</summary>
public class AuthentixException : Exception
{
    public AuthentixException(string message) : base(message) { }

    public AuthentixException(string message, Exception inner) : base(message, inner) { }
}

/// <summary>Typed so that each app can point to its own way of installing the emulator.</summary>
public sealed class BackendNotInstalledException(string backendId, string backendName)
    : AuthentixException($"{backendName} is not installed.")
{
    public string BackendId { get; } = backendId;
}
