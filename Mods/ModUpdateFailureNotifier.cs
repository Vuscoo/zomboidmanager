namespace ZomboidManager;

/// <summary>
/// Suppresses repeated auto-restart failure notifications for the same reason.
/// A failed restart keeps the mod update pending, so every scheduled check can
/// retry it; the user should still see each distinct failure only once.
/// </summary>
public sealed class ModUpdateFailureNotifier
{
    private string? _lastSignature;

    public bool ShouldNotify(string signature)
    {
        if (string.Equals(_lastSignature, signature, StringComparison.Ordinal))
            return false;

        _lastSignature = signature;
        return true;
    }

    public void Reset() => _lastSignature = null;
}
