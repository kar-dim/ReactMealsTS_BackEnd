namespace ReactMeals_WebApi.Common;

public enum ErrorKind { None, Validation, NotFound, Conflict, Upstream }

public record Result(ErrorKind Kind, string Error)
{
    public bool IsSuccess => Kind == ErrorKind.None;
    public static Result Success() => new(ErrorKind.None, null);
    public static Result Failure(ErrorKind kind, string error) => new(kind, error);
}

public record Result<T>(ErrorKind Kind, string Error, T Value) : Result(Kind, Error)
{
    public static Result<T> Success(T value) => new(ErrorKind.None, null, value);
    public static new Result<T> Failure(ErrorKind kind, string error) => new(kind, error, default);
}
