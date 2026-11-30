namespace SharkSave {
    [System.Serializable]
    public class Result {
        public bool Success { get; set; }
        public string ErrorMessage { get; set; }
        public static Result Ok() => new Result { Success = true };
        public static Result Fail(string error) => new Result { Success = false, ErrorMessage = error };
    }

    public sealed class Result<T> : Result {
        public T Value { get; private set; }
        public static Result<T> Ok(T value) => new Result<T> { Success = true, Value = value };
        public static new Result<T> Fail(string error) => new Result<T> { Success = false, ErrorMessage = error };
    }
}
