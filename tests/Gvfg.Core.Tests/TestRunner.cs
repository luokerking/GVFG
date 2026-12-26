using System.Reflection;

namespace Gvfg.Core.Tests;

[AttributeUsage(AttributeTargets.Method)]
internal sealed class TestAttribute : Attribute
{
}

internal static class Assert
{
    public static void True(bool condition, string? message = null)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message ?? "Expected condition to be true.");
        }
    }

    public static void False(bool condition, string? message = null) =>
        True(!condition, message ?? "Expected condition to be false.");

    public static void Equal<T>(T expected, T actual, string? message = null)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new InvalidOperationException(message ?? $"Expected '{expected}', got '{actual}'.");
        }
    }

    public static void Null(object? value, string? message = null)
    {
        if (value is not null)
        {
            throw new InvalidOperationException(message ?? $"Expected null, got '{value}'.");
        }
    }

    public static void Near(double expected, double actual, double tolerance, string? message = null)
    {
        if (double.IsNaN(actual) || Math.Abs(expected - actual) > tolerance)
        {
            throw new InvalidOperationException(
                message ?? $"Expected {expected} ± {tolerance}, got {actual}.");
        }
    }

    public static void Throws<TException>(Action action, string? message = null)
        where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException)
        {
            return;
        }

        throw new InvalidOperationException(message ?? $"Expected {typeof(TException).Name} to be thrown.");
    }

    public static void Finite(ReadOnlySpan<float> samples, string? context = null)
    {
        for (int i = 0; i < samples.Length; i++)
        {
            if (!float.IsFinite(samples[i]))
            {
                throw new InvalidOperationException(
                    $"Non-finite sample at index {i} ({context ?? "buffer"}).");
            }
        }
    }
}

internal static class TestRunner
{
    public static int RunAll()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        MethodInfo[] tests = typeof(TestRunner).Assembly
            .GetTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Where(method => method.GetCustomAttribute<TestAttribute>() is not null)
            .OrderBy(method => method.DeclaringType?.Name, StringComparer.Ordinal)
            .ThenBy(method => method.Name, StringComparer.Ordinal)
            .ToArray();

        int passed = 0;
        int failed = 0;

        foreach (MethodInfo test in tests)
        {
            try
            {
                test.Invoke(null, null);
                passed++;
                Console.WriteLine($"  PASS  {test.DeclaringType?.Name}.{test.Name}");
            }
            catch (TargetInvocationException exception)
            {
                failed++;
                Console.WriteLine($"  FAIL  {test.DeclaringType?.Name}.{test.Name}");
                Console.WriteLine($"        {exception.InnerException?.GetType().Name}: {exception.InnerException?.Message}");
            }
        }

        Console.WriteLine();
        Console.WriteLine($"Tests: {passed + failed}, passed: {passed}, failed: {failed}");
        return failed == 0 ? 0 : 1;
    }
}
