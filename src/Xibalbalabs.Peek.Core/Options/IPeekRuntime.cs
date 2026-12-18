namespace Xibalbalabs.Peek;

/// <summary>Tells integrations whether Peek is allowed to capture data in this process.</summary>
public interface IPeekRuntime
{
    /// <summary><see langword="true"/> in the Development environment, or when explicitly allowed elsewhere.</summary>
    bool IsEnabled { get; }
}
