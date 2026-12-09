namespace RollCall.Services;

public record ServiceResult(bool Ok, string? Error = null)
{
    public static ServiceResult Success() => new(true);
    public static ServiceResult Fail(string error) => new(false, error);
}

public record ServiceResult<T>(bool Ok, T? Value = default, string? Error = null)
{
    public static ServiceResult<T> Success(T value) => new(true, value);
    public static ServiceResult<T> Fail(string error) => new(false, default, error);
}