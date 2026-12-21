using System.Reflection;
using System.Runtime.Loader;

namespace StreamScribe.Studio.Services;

/// <summary>
/// Loads a user assembly into the default load context (the same mechanism the
/// CLI tool uses), with dependency resolution relative to the assembly.
/// </summary>
internal static class AssemblyLoader
{
    private static readonly HashSet<string> HookedPaths = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Loads the assembly at <paramref name="path"/> (once per path; repeat calls return the loaded assembly).</summary>
    public static Assembly Load(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var resolver = new AssemblyDependencyResolver(fullPath);
        lock (HookedPaths)
        {
            if (HookedPaths.Add(fullPath))
            {
                AssemblyLoadContext.Default.Resolving += (_, name) =>
                {
                    var resolved = resolver.ResolveAssemblyToPath(name);
                    return resolved is null ? null : AssemblyLoadContext.Default.LoadFromAssemblyPath(resolved);
                };
            }
        }

        return AssemblyLoadContext.Default.LoadFromAssemblyPath(fullPath);
    }

    /// <summary>Returns all types in <paramref name="assembly"/>, tolerating types whose dependencies are missing.</summary>
    public static IReadOnlyList<Type> GetLoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            return ex.Types.Where(type => type is not null).Cast<Type>().ToArray();
        }
    }
}
