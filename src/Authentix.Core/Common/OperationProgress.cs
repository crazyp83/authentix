namespace Authentix.Core.Common;

/// <param name="Fraction">0 to 1, or null when the total is unknown.</param>
public readonly record struct OperationProgress(string Stage, double? Fraction = null);
