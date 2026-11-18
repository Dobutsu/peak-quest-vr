using Mono.Cecil;
using Mono.Cecil.Cil;

// Lists everything the game's assemblies take from one assembly (by default Steamworks.NET): the types and members
// a stand-in with the same name must have, with the assemblies that use each. Roadmap B2 (SteamShim).
//   SteamRefScan <dir with the game's dlls> [<assembly name>]

//   SteamRefScan <dir> --check <stand-in.dll>   resolves every reference against the stand-in instead: lists what
//                                                is missing (exit 1) or says that all of it links
var dir = args.Length > 0 ? args[0] : throw new ArgumentException("usage: SteamRefScan <dir> [<assembly name>] [--check <dll>]");
var checkAt = Array.IndexOf(args, "--check");
var standIn = checkAt >= 0 ? args[checkAt + 1] : null;
var target = args.Length > 1 && args[1] != "--check" ? args[1] : "com.rlabrecque.steamworks.net";
if (standIn != null) return Check(dir, standIn, target);
var uses = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);

void Note(string what, string user)
{
    if (!uses.TryGetValue(what, out var set)) uses[what] = set = new SortedSet<string>();
    set.Add(user);
}

bool FromTarget(TypeReference? t)
{
    while (t is TypeSpecification spec) t = spec.ElementType;
    return t?.Scope is AssemblyNameReference a && a.Name == target;
}

void NoteType(TypeReference? t, string user)
{
    if (t is null) return;
    if (t is GenericInstanceType git)
    {
        NoteType(git.ElementType, user);
        foreach (var g in git.GenericArguments) NoteType(g, user);
        return;
    }
    if (t is TypeSpecification spec) { NoteType(spec.ElementType, user); return; }
    if (FromTarget(t)) Note("type   " + t.FullName, user);
}

foreach (var path in Directory.GetFiles(dir, "*.dll").OrderBy(p => p))
{
    AssemblyDefinition asm;
    try { asm = AssemblyDefinition.ReadAssembly(path); } catch { continue; }
    if (asm.Name.Name == target || !asm.MainModule.AssemblyReferences.Any(r => r.Name == target)) continue;
    var user = asm.Name.Name;
    foreach (var t in asm.MainModule.GetTypeReferences()) if (FromTarget(t)) Note("type   " + t.FullName, user);
    foreach (var m in asm.MainModule.GetMemberReferences())
    {
        if (!FromTarget(m.DeclaringType)) continue;
        var kind = m is FieldReference ? "field " : "method";
        Note($"{kind} {m.FullName}", user);
    }
    // Members of the target used as base types, fields, parameters (types only; members come from the refs above)
    foreach (var type in asm.MainModule.GetTypes())
    {
        NoteType(type.BaseType, user);
        foreach (var f in type.Fields) NoteType(f.FieldType, user);
        foreach (var md in type.Methods)
        {
            NoteType(md.ReturnType, user);
            foreach (var p in md.Parameters) NoteType(p.ParameterType, user);
            if (md.HasBody) foreach (var v in md.Body.Variables) NoteType(v.VariableType, user);
        }
    }
}

foreach (var (what, users) in uses)
    Console.WriteLine($"{what}    <- {string.Join(", ", users)}");
Console.Error.WriteLine($"{uses.Count} types and members of {target}");
return 0;

static int Check(string dir, string standInPath, string target)
{
    var standIn = AssemblyDefinition.ReadAssembly(standInPath);
    var resolver = new DefaultAssemblyResolver();
    resolver.AddSearchDirectory(dir);
    resolver.ResolveFailure += (_, name) => name.Name == target ? standIn : null;
    var missing = new SortedSet<string>();
    var checkedCount = 0;
    foreach (var path in Directory.GetFiles(dir, "*.dll").OrderBy(p => p))
    {
        AssemblyDefinition asm;
        try { asm = AssemblyDefinition.ReadAssembly(path, new ReaderParameters { AssemblyResolver = new StandInResolver(resolver, standIn, target) }); }
        catch { continue; }
        if (asm.Name.Name == target || !asm.MainModule.AssemblyReferences.Any(r => r.Name == target)) continue;
        bool Ours(TypeReference t) { while (t is TypeSpecification s) t = s.ElementType; return t.Scope is AssemblyNameReference a && a.Name == target; }
        foreach (var t in asm.MainModule.GetTypeReferences().Where(Ours))
        {
            checkedCount++;
            if (t.Resolve() == null) missing.Add($"type   {t.FullName}    <- {asm.Name.Name}");
        }
        foreach (var m in asm.MainModule.GetMemberReferences().Where(m => Ours(m.DeclaringType)))
        {
            checkedCount++;
            IMemberDefinition? resolved = null;
            try { resolved = m.Resolve(); } catch { }
            if (resolved == null) missing.Add($"member {m.FullName}    <- {asm.Name.Name}");
        }
    }
    foreach (var m in missing) Console.WriteLine(m);
    Console.Error.WriteLine(missing.Count == 0 ? $"all {checkedCount} references link against {standInPath}" : $"{missing.Count} of {checkedCount} references missing");
    return missing.Count == 0 ? 0 : 1;
}

sealed class StandInResolver : IAssemblyResolver
{
    private readonly IAssemblyResolver inner;
    private readonly AssemblyDefinition standIn;
    private readonly string target;
    public StandInResolver(IAssemblyResolver inner, AssemblyDefinition standIn, string target) { this.inner = inner; this.standIn = standIn; this.target = target; }
    public AssemblyDefinition Resolve(AssemblyNameReference name) => name.Name == target ? standIn : inner.Resolve(name);
    public AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters parameters) => name.Name == target ? standIn : inner.Resolve(name, parameters);
    public void Dispose() { }
}
