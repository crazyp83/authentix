namespace Authentix.Core.Common;

/// <summary>An expected failure whose message is written for the person using the app.</summary>
public class AuthentixException : Exception
{
    public AuthentixException(string message) : base(message) { }

    public AuthentixException(string message, Exception inner) : base(message, inner) { }
}
