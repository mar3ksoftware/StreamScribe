using System.Runtime.Loader;
using StreamScribe.Serialization;

try
{
    switch (args)
    {
        case ["baseline", "compare", var expected, var actual]:
            if (ScribeDebug.BaselinesMatch(File.ReadAllText(expected), File.ReadAllText(actual)))
            {
                return 0;
            }
            Console.Error.WriteLine("Recorded member orders or union cases differ.");
            return 1;
        case ["inspect", var dll, var type, var capture]:
            Console.WriteLine(ScribeDebug.Inspect(LoadModel(dll, type), File.ReadAllBytes(capture)));
            return 0;
        case ["schema", "json", var dll, var type]:
            Console.WriteLine(ScribeSchema.ToJsonSchema(LoadModel(dll, type)));
            return 0;
        case ["schema", "ts", var dll, var type]:
            Console.WriteLine(ScribeSchema.ToTypeScript(LoadModel(dll, type)));
            return 0;
        case ["baseline", "verify", var baseline, var dll, .. var names] when names.Length > 0:
            var assembly = LoadModelAssembly(dll);
            ScribeDebug.VerifyBaseline(File.ReadAllText(baseline), names.Select(name => assembly.GetType(name, throwOnError: true)!));
            return 0;
        default:
            Console.Error.WriteLine("streamscribe baseline compare OLD NEW | baseline verify BASELINE DLL TYPE [TYPE ...] | inspect DLL TYPE CAPTURE | schema json|ts DLL TYPE");
            return 2;
    }
}
catch (Exception exception) when (exception is IOException or ArgumentException or TypeLoadException or NotSupportedException or FormatException or ScribeSerializationException or BadImageFormatException)
{
    Console.Error.WriteLine(exception.Message);
    return 1;
}

static Type LoadModel(string path, string name) => LoadModelAssembly(path).GetType(name, throwOnError: true)!;

static System.Reflection.Assembly LoadModelAssembly(string path)
{
    var fullPath = Path.GetFullPath(path);
    var resolver = new AssemblyDependencyResolver(fullPath);
    AssemblyLoadContext.Default.Resolving += (context, name) =>
    {
        var resolved = resolver.ResolveAssemblyToPath(name);
        return resolved is null ? null : context.LoadFromAssemblyPath(resolved);
    };
    return AssemblyLoadContext.Default.LoadFromAssemblyPath(fullPath);
}
