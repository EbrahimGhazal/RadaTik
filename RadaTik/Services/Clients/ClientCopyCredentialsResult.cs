namespace RadaTik.Services.Clients;

public sealed class ClientCopyCredentialsResult
{
    public bool Success { get; init; }
    public string? Message { get; init; }
    public string UserName { get; init; } = string.Empty;
    public string Password { get; init; } = string.Empty;
    public bool PasswordAvailable { get; init; }

    public static ClientCopyCredentialsResult Fail(string message) =>
        new() { Success = false, Message = message };

    public static ClientCopyCredentialsResult Ok(string userName, string? password) =>
        new()
        {
            Success = true,
            UserName = userName,
            Password = password ?? string.Empty,
            PasswordAvailable = !string.IsNullOrEmpty(password)
        };
}
