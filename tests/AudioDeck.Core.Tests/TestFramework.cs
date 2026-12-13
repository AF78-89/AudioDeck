using System.Diagnostics;
using System.Reflection;

namespace AudioDeck.Core.Tests;

[AttributeUsage(AttributeTargets.Method)]
internal sealed class TestAttribute : Attribute;

internal sealed class AssertionException(string message) : Exception(message);

internal static class Assert
{
    public static void True(bool condition, string? message = null)
    {
        if (!condition)
        {
            throw new AssertionException(message ?? "Expected true.");
        }
    }

    public static void False(bool condition, string? message = null) => True(!condition, message ?? "Expected false.");

    public static void Equal<T>(T expected, T actual, string? message = null)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new AssertionException($"{message} Expected: <{expected}> Actual: <{actual}>".Trim());
        }
    }

    public static void Near(double expected, double actual, double tolerance = 1e-4)
    {
        if (Math.Abs(expected - actual) > tolerance)
        {
            throw new AssertionException($"Expected {expected} ± {tolerance}, got {actual}.");
        }
    }

    public static void Null(object? value) => True(value is null, $"Expected null, got <{value}>.");

    public static T NotNull<T>(T? value)
        where T : class
    {
        True(value is not null, "Expected non-null.");
        return value!;
    }
}

internal static class Program
{
    public static int Main(string[] args)
    {
        var filter = args.FirstOrDefault();
        var tests = typeof(Program).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
            .Where(m => m.GetCustomAttribute<TestAttribute>() is not null)
            .Where(m => filter is null || $"{m.DeclaringType!.Name}.{m.Name}".Contains(filter, StringComparison.OrdinalIgnoreCase))
            .OrderBy(m => m.DeclaringType!.Name).ThenBy(m => m.Name)
            .ToList();

        var failed = 0;
        var sw = Stopwatch.StartNew();
        foreach (var test in tests)
        {
            var name = $"{test.DeclaringType!.Name}.{test.Name}";
            try
            {
                var instance = test.IsStatic ? null : Activator.CreateInstance(test.DeclaringType!);
                test.Invoke(instance, null);
                (instance as IDisposable)?.Dispose();
                Console.WriteLine($"  PASS  {name}");
            }
            catch (TargetInvocationException ex)
            {
                failed++;
                Console.WriteLine($"  FAIL  {name}\n        {ex.InnerException?.GetType().Name}: {ex.InnerException?.Message}");
            }
        }

        Console.WriteLine();
        Console.WriteLine($"{tests.Count - failed}/{tests.Count} passed in {sw.ElapsedMilliseconds} ms");
        return failed;
    }
}
