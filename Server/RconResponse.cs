namespace ZomboidManager;

/// <summary>
/// RCON responses are acknowledgements, not filesystem durability guarantees.
/// Save is only treated as confirmed when the server explicitly says so.
/// </summary>
public static class RconResponse
{
    public static bool IsSuccess(string? response) =>
        !string.IsNullOrWhiteSpace(response)
        && !response.StartsWith("RCON error", StringComparison.OrdinalIgnoreCase);

    public static bool IsSaveConfirmed(string? response)
    {
        if (!IsSuccess(response))
            return false;

        string value = response!.Trim().TrimEnd('.', '!', ' ').ToLowerInvariant();
        return value is "world saved"
            or "save complete"
            or "save completed"
            or "save successful"
            or "saved successfully"
            or "successfully saved"
            or "saved";
    }
}
