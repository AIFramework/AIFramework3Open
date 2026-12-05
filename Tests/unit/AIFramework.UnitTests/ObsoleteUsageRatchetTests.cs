using System.Collections.Immutable;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;
using AIFramework.UnitTests.Dsp;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// Храповик на устаревший API. <c>.editorconfig</c> понижает CS0618 до подсказки, поэтому вызов члена с
/// <see cref="ObsoleteAttribute"/> сборка не показывает. Тест читает IL всех сборок решения AIFramework.Full.sln
/// (и AI.ML.Integration — его CI собирает отдельно) и находит обращения к устаревшим членам и типам репозитория.
/// </summary>
/// <remarks>
/// Не считаются, как и у компилятора: обращения внутри устаревшего члена или типа (это сами адаптеры). Кроме того, в
/// тестах (каталог Tests) не считаются строки внутри <c>#pragma warning disable CS0618</c> — так помечены тесты,
/// которые проверяют адаптер. В src такая прагма обход не прячет. Сторонний устаревший API (SkiaSharp,
/// BinaryFormatter) сюда не входит — храповик о своих адаптерах. Число в <see cref="Ratchet"/> только убывает.
/// </remarks>
public sealed partial class ObsoleteUsageRatchetTests
{
    /// <summary>
    /// Обращений к устаревшим членам вне адаптеров (пары «вызывающий метод — устаревший член»). Было 27 (30.11.2026),
    /// механические переведены на канон; последнее — FastHilbert.ComputeIQ на Filters.ButterworthLowCFH — переведено
    /// на IirDesign + FilterZeroPhase в волне 7 (сверено со scipy, результат изменился — CHANGELOG).
    /// </summary>
    private const int Ratchet = 0;

    [Fact]
    public void ObsoleteMembers_AreNotUsedOutsideAdapters()
    {
        List<string> uses = FindUses(out int scanned);
        Assert.True(scanned > 40, $"Найдено только {scanned} собранных сборок решения — сначала соберите AIFramework.Full.sln.");

        string list = string.Join(Environment.NewLine, uses);
        Assert.True(uses.Count <= Ratchet,
            $"Обращений к [Obsolete]-членам вне адаптеров: {uses.Count}, храповик {Ratchet}. Переведите на канон:{Environment.NewLine}{list}");
        Assert.True(uses.Count == Ratchet,
            $"Обращений стало меньше ({uses.Count} < {Ratchet}) — уменьшите Ratchet в {nameof(ObsoleteUsageRatchetTests)}.");
    }

    // ---------------------------------------------------------------- поиск

    internal static List<string> FindUses(out int scanned)
    {
        string root = DspGolden.RepositoryRoot;
        string config = AppContext.BaseDirectory.Contains($"{Path.DirectorySeparatorChar}Debug{Path.DirectorySeparatorChar}", StringComparison.Ordinal) ? "Debug" : "Release";

        var modules = new List<Module>();
        foreach (string project in SolutionProjects(root))
        {
            string? dll = OutputOf(project, config);
            if (dll != null)
            {
                modules.Add(new Module(dll, Path.GetRelativePath(root, project).Replace('\\', '/').StartsWith("Tests/", StringComparison.Ordinal)));
            }
        }

        scanned = modules.Count;
        var obsolete = new HashSet<string>(StringComparer.Ordinal);
        foreach (Module m in modules)
        {
            m.CollectObsolete(obsolete);
        }

        var uses = new SortedSet<string>(StringComparer.Ordinal);
        foreach (Module m in modules)
        {
            m.CollectUses(obsolete, uses);
            m.Dispose();
        }

        return [.. uses];
    }

    private static IEnumerable<string> SolutionProjects(string root)
    {
        foreach (Match match in SlnProject().Matches(File.ReadAllText(Path.Combine(root, "AIFramework.Full.sln"))))
        {
            string path = Path.Combine(root, match.Groups[1].Value.Replace('\\', Path.DirectorySeparatorChar));
            if (File.Exists(path))
            {
                yield return path;
            }
        }

        yield return Path.Combine(root, "Tests", "AI.ML.Integration", "AI.ML.Integration.csproj");
    }

    private static string? OutputOf(string project, string config)
    {
        string text = File.ReadAllText(project);
        Match name = AssemblyNameTag().Match(text);
        string asm = name.Success ? name.Groups[1].Value.Trim() : Path.GetFileNameWithoutExtension(project);
        string bin = Path.Combine(Path.GetDirectoryName(project)!, "bin", config);
        if (!Directory.Exists(bin))
        {
            return null;
        }

        return Directory.EnumerateFiles(bin, asm + ".dll", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}ref{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
    }

    [GeneratedRegex(@"Project\(""\{[^}]+\}""\)\s*=\s*""[^""]*""\s*,\s*""([^""]+\.csproj)""")]
    private static partial Regex SlnProject();

    [GeneratedRegex(@"<AssemblyName>([^<]+)</AssemblyName>")]
    private static partial Regex AssemblyNameTag();

    [GeneratedRegex(@"^\s*#pragma\s+warning\s+(disable|restore)\b(.*)$")]
    private static partial Regex Pragma();

    // ---------------------------------------------------------------- одна сборка

    private sealed class Module : IDisposable
    {
        private static readonly Dictionary<ushort, OperandType> Operands = typeof(OpCodes)
            .GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            .Select(f => (OpCode)f.GetValue(null)!)
            .ToDictionary(o => (ushort)o.Value, o => o.OperandType);

        private readonly PEReader _pe;
        private readonly MetadataReader _md;
        private readonly MetadataReaderProvider? _pdb;
        private readonly bool _isTest;
        private readonly string _name;
        private readonly SignatureNames _names;

        public Module(string path, bool isTest)
        {
            _pe = new PEReader(File.OpenRead(path));
            _md = _pe.GetMetadataReader();
            _isTest = isTest;
            _name = _md.GetString(_md.GetAssemblyDefinition().Name);
            _names = new SignatureNames(_md);
            string pdb = Path.ChangeExtension(path, ".pdb");
            if (isTest && File.Exists(pdb))
            {
                try
                {
                    _pdb = MetadataReaderProvider.FromPortablePdbStream(File.OpenRead(pdb));
                }
                catch (BadImageFormatException)
                {
                    _pdb = null;
                }
            }
        }

        public void Dispose()
        {
            _pdb?.Dispose();
            _pe.Dispose();
        }

        // ---- устаревшие члены сборки

        public void CollectObsolete(HashSet<string> sink)
        {
            foreach (TypeDefinitionHandle th in _md.TypeDefinitions)
            {
                TypeDefinition type = _md.GetTypeDefinition(th);
                string typeName = _names.TypeDef(th);
                bool typeObsolete = IsObsolete(type.GetCustomAttributes());
                if (typeObsolete)
                {
                    sink.Add("T:" + typeName);
                }

                var accessorObsolete = new HashSet<MethodDefinitionHandle>();
                foreach (PropertyDefinitionHandle ph in type.GetProperties())
                {
                    PropertyDefinition p = _md.GetPropertyDefinition(ph);
                    if (IsObsolete(p.GetCustomAttributes()))
                    {
                        PropertyAccessors a = p.GetAccessors();
                        if (!a.Getter.IsNil) { accessorObsolete.Add(a.Getter); }
                        if (!a.Setter.IsNil) { accessorObsolete.Add(a.Setter); }
                    }
                }

                foreach (EventDefinitionHandle eh in type.GetEvents())
                {
                    EventDefinition e = _md.GetEventDefinition(eh);
                    if (IsObsolete(e.GetCustomAttributes()))
                    {
                        EventAccessors a = e.GetAccessors();
                        if (!a.Adder.IsNil) { accessorObsolete.Add(a.Adder); }
                        if (!a.Remover.IsNil) { accessorObsolete.Add(a.Remover); }
                    }
                }

                foreach (MethodDefinitionHandle mh in type.GetMethods())
                {
                    MethodDefinition m = _md.GetMethodDefinition(mh);
                    if (IsObsolete(m.GetCustomAttributes()) || accessorObsolete.Contains(mh))
                    {
                        sink.Add(MethodKey(typeName, _md.GetString(m.Name), m.Signature));
                    }
                }

                foreach (FieldDefinitionHandle fh in type.GetFields())
                {
                    FieldDefinition f = _md.GetFieldDefinition(fh);
                    if (IsObsolete(f.GetCustomAttributes()))
                    {
                        sink.Add("F:" + typeName + "::" + _md.GetString(f.Name));
                    }
                }
            }
        }

        // ---- обращения

        public void CollectUses(HashSet<string> obsolete, SortedSet<string> sink)
        {
            foreach (TypeDefinitionHandle th in _md.TypeDefinitions)
            {
                TypeDefinition type = _md.GetTypeDefinition(th);
                foreach (MethodDefinitionHandle mh in type.GetMethods())
                {
                    MethodDefinition method = _md.GetMethodDefinition(mh);
                    if (method.RelativeVirtualAddress == 0 || InObsoleteContext(th, mh))
                    {
                        continue;
                    }

                    MethodBodyBlock body = _pe.GetMethodBody(method.RelativeVirtualAddress);
                    foreach ((int offset, string target) in Targets(body.GetILReader()))
                    {
                        if (IsObsoleteTarget(target, obsolete) && !Suppressed(mh, offset))
                        {
                            sink.Add($"{_name}: {_names.TypeDef(th)}.{_md.GetString(method.Name)} → {Pretty(target)}");
                        }
                    }
                }
            }
        }

        private static string Pretty(string key) => key[2..];

        private static bool IsObsoleteTarget(string target, HashSet<string> obsolete)
        {
            if (obsolete.Contains(target))
            {
                return true;
            }

            // Член устаревшего типа (или вложенного в устаревший) — тоже устаревший API
            string type = target.StartsWith("T:", StringComparison.Ordinal) ? target[2..] : DeclaringType(target);
            for (string? t = type; !string.IsNullOrEmpty(t); t = Outer(t))
            {
                if (obsolete.Contains("T:" + t))
                {
                    return true;
                }
            }

            return false;
        }

        private static string DeclaringType(string key)
        {
            string body = key[2..];
            int paren = body.IndexOf('(', StringComparison.Ordinal);
            string head = paren < 0 ? body : body[..paren];
            int dot = head.LastIndexOf("::", StringComparison.Ordinal);
            return dot < 0 ? head : head[..dot];
        }

        private static string? Outer(string type)
        {
            int plus = type.LastIndexOf('/');
            return plus < 0 ? null : type[..plus];
        }

        private IEnumerable<(int Offset, string Target)> Targets(BlobReader il)
        {
            while (il.RemainingBytes > 0)
            {
                int offset = il.Offset;
                ushort code = il.ReadByte();
                if (code == 0xFE)
                {
                    code = (ushort)(0xFE00 | il.ReadByte());
                }

                OperandType kind = Operands.TryGetValue(code, out OperandType k) ? k : OperandType.InlineNone;
                switch (kind)
                {
                    case OperandType.InlineMethod:
                    case OperandType.InlineField:
                    case OperandType.InlineTok:
                    case OperandType.InlineType:
                        {
                            int token = il.ReadInt32();
                            int table = (int)((uint)token >> 24);
                            if (table is not (0x01 or 0x02 or 0x04 or 0x06 or 0x0A or 0x1B or 0x2B))
                            {
                                throw new InvalidOperationException($"Неожиданный маркер 0x{token:X8} у кода 0x{code:X4} на смещении {offset}");
                            }

                            string? target = Resolve(MetadataTokens.EntityHandle(token));
                            if (target != null)
                            {
                                yield return (offset, target);
                            }

                            break;
                        }

                    case OperandType.InlineSwitch:
                        {
                            int branches = il.ReadInt32();
                            il.Offset += 4 * branches;
                            break;
                        }
                    case OperandType.ShortInlineBrTarget:
                    case OperandType.ShortInlineI:
                    case OperandType.ShortInlineVar:
                        il.Offset += 1;
                        break;
                    case OperandType.InlineVar:
                        il.Offset += 2;
                        break;
                    case OperandType.InlineI8:
                    case OperandType.InlineR:
                        il.Offset += 8;
                        break;
                    case OperandType.InlineNone:
                        break;
                    default:
                        il.Offset += 4;
                        break;
                }
            }
        }

        private string? Resolve(EntityHandle handle)
        {
            switch (handle.Kind)
            {
                case HandleKind.MethodDefinition:
                    {
                        MethodDefinition m = _md.GetMethodDefinition((MethodDefinitionHandle)handle);
                        return MethodKey(_names.TypeDef(m.GetDeclaringType()), _md.GetString(m.Name), m.Signature);
                    }

                case HandleKind.FieldDefinition:
                    {
                        FieldDefinition f = _md.GetFieldDefinition((FieldDefinitionHandle)handle);
                        return "F:" + _names.TypeDef(f.GetDeclaringType()) + "::" + _md.GetString(f.Name);
                    }

                case HandleKind.MethodSpecification:
                    return Resolve(_md.GetMethodSpecification((MethodSpecificationHandle)handle).Method);

                case HandleKind.MemberReference:
                    {
                        MemberReference r = _md.GetMemberReference((MemberReferenceHandle)handle);
                        string? parent = _names.Parent(r.Parent);
                        if (parent == null)
                        {
                            return null;
                        }

                        string name = _md.GetString(r.Name);
                        return r.GetKind() == MemberReferenceKind.Field
                            ? "F:" + parent + "::" + name
                            : MethodKey(parent, name, r.Signature);
                    }

                case HandleKind.TypeDefinition:
                    return "T:" + _names.TypeDef((TypeDefinitionHandle)handle);
                case HandleKind.TypeReference:
                    return "T:" + _names.TypeRef((TypeReferenceHandle)handle);
                case HandleKind.TypeSpecification:
                    {
                        string? t = _names.Parent(handle);
                        return t == null ? null : "T:" + t;
                    }

                default:
                    return null;
            }
        }

        private string MethodKey(string type, string name, BlobHandle signature)
        {
            BlobReader blob = _md.GetBlobReader(signature);
            MethodSignature<string> sig = new SignatureDecoder<string, object?>(_names, _md, null).DecodeMethodSignature(ref blob);
            return "M:" + type + "::" + name + "(" + string.Join(",", sig.ParameterTypes) + ")";
        }

        // ---- контекст адаптера

        private bool InObsoleteContext(TypeDefinitionHandle th, MethodDefinitionHandle mh)
        {
            MethodDefinition method = _md.GetMethodDefinition(mh);
            if (IsObsolete(method.GetCustomAttributes()) || AccessorOfObsolete(th, mh))
            {
                return true;
            }

            // Лямбды, локальные функции, итераторы и async: <Имя>b__…, <Имя>g__…, <Имя>d__… — контекст исходного метода
            string? origin = Origin(_md.GetString(method.Name));
            for (TypeDefinitionHandle t = th; !t.IsNil; t = _md.GetTypeDefinition(t).GetDeclaringType())
            {
                TypeDefinition type = _md.GetTypeDefinition(t);
                if (IsObsolete(type.GetCustomAttributes()))
                {
                    return true;
                }

                origin ??= Origin(_md.GetString(type.Name));
                if (origin != null && type.GetMethods().Any(h => h != mh && _md.GetString(_md.GetMethodDefinition(h).Name) == origin
                                                                  && (IsObsolete(_md.GetMethodDefinition(h).GetCustomAttributes()) || AccessorOfObsolete(t, h))))
                {
                    return true;
                }
            }

            return false;
        }

        private static string? Origin(string name)
        {
            if (!name.StartsWith('<'))
            {
                return null;
            }

            int close = name.IndexOf('>', StringComparison.Ordinal);
            return close > 1 ? name[1..close] : null;
        }

        private bool AccessorOfObsolete(TypeDefinitionHandle th, MethodDefinitionHandle mh)
        {
            TypeDefinition type = _md.GetTypeDefinition(th);
            foreach (PropertyDefinitionHandle ph in type.GetProperties())
            {
                PropertyDefinition p = _md.GetPropertyDefinition(ph);
                PropertyAccessors a = p.GetAccessors();
                if ((a.Getter == mh || a.Setter == mh) && IsObsolete(p.GetCustomAttributes()))
                {
                    return true;
                }
            }

            foreach (EventDefinitionHandle eh in type.GetEvents())
            {
                EventDefinition e = _md.GetEventDefinition(eh);
                EventAccessors a = e.GetAccessors();
                if ((a.Adder == mh || a.Remover == mh) && IsObsolete(e.GetCustomAttributes()))
                {
                    return true;
                }
            }

            return false;
        }

        private bool IsObsolete(CustomAttributeHandleCollection attributes)
        {
            bool obsolete = false, generated = false;
            foreach (CustomAttributeHandle h in attributes)
            {
                CustomAttribute a = _md.GetCustomAttribute(h);
                string? type = a.Constructor.Kind switch
                {
                    HandleKind.MemberReference => _names.Parent(_md.GetMemberReference((MemberReferenceHandle)a.Constructor).Parent),
                    HandleKind.MethodDefinition => _names.TypeDef(_md.GetMethodDefinition((MethodDefinitionHandle)a.Constructor).GetDeclaringType()),
                    _ => null,
                };
                if (type == "System.ObsoleteAttribute")
                {
                    obsolete = true;
                }
                else if (type == "System.Runtime.CompilerServices.CompilerFeatureRequiredAttribute")
                {
                    // Компилятор сам ставит [Obsolete] на конструкторы типов с required-членами — это не устаревший API
                    generated = true;
                }
            }

            return obsolete && !generated;
        }

        // ---- прагма в тестах

        private readonly Dictionary<string, bool[]> _suppressedLines = new(StringComparer.OrdinalIgnoreCase);

        private bool Suppressed(MethodDefinitionHandle mh, int offset)
        {
            if (!_isTest || _pdb == null)
            {
                return false;
            }

            MetadataReader pdb = _pdb.GetMetadataReader();
            MethodDebugInformation info = pdb.GetMethodDebugInformation(mh.ToDebugInformationHandle());
            SequencePoint? best = null;
            foreach (SequencePoint sp in info.GetSequencePoints())
            {
                if (sp.IsHidden || sp.Offset > offset)
                {
                    continue;
                }

                best = sp;
            }

            if (best is not SequencePoint point)
            {
                return false;
            }

            string file = pdb.GetString(pdb.GetDocument(point.Document).Name);
            if (!_suppressedLines.TryGetValue(file, out bool[]? lines))
            {
                lines = SuppressedLines(file);
                _suppressedLines[file] = lines;
            }

            // Оператор на нескольких строках: прагма может стоять внутри него, перед строкой с вызовом
            for (int line = Math.Max(point.StartLine - 1, 0); line <= point.EndLine - 1 && line < lines.Length; line++)
            {
                if (lines[line])
                {
                    return true;
                }
            }

            return false;
        }

        private static bool[] SuppressedLines(string file)
        {
            if (!File.Exists(file))
            {
                return [];
            }

            string[] text = File.ReadAllLines(file);
            var result = new bool[text.Length];
            bool off = false;
            for (int i = 0; i < text.Length; i++)
            {
                Match m = Pragma().Match(text[i]);
                if (m.Success && (m.Groups[2].Value.Contains("CS0618", StringComparison.Ordinal) || m.Groups[2].Value.Contains("618", StringComparison.Ordinal)))
                {
                    off = m.Groups[1].Value == "disable";
                }

                result[i] = off;
            }

            return result;
        }
    }

    // ---------------------------------------------------------------- имена типов в подписях

    private sealed class SignatureNames(MetadataReader md) : ISignatureTypeProvider<string, object?>
    {
        public string TypeDef(TypeDefinitionHandle handle)
        {
            TypeDefinition t = md.GetTypeDefinition(handle);
            string name = md.GetString(t.Name);
            TypeDefinitionHandle outer = t.GetDeclaringType();
            if (!outer.IsNil)
            {
                return TypeDef(outer) + "/" + name;
            }

            string ns = md.GetString(t.Namespace);
            return ns.Length == 0 ? name : ns + "." + name;
        }

        public string TypeRef(TypeReferenceHandle handle)
        {
            TypeReference t = md.GetTypeReference(handle);
            string name = md.GetString(t.Name);
            if (t.ResolutionScope.Kind == HandleKind.TypeReference)
            {
                return TypeRef((TypeReferenceHandle)t.ResolutionScope) + "/" + name;
            }

            string ns = md.GetString(t.Namespace);
            return ns.Length == 0 ? name : ns + "." + name;
        }

        /// <summary>Тип-владелец члена; для обобщённого экземпляра — определение типа.</summary>
        public string? Parent(EntityHandle parent)
        {
            switch (parent.Kind)
            {
                case HandleKind.TypeDefinition:
                    return TypeDef((TypeDefinitionHandle)parent);
                case HandleKind.TypeReference:
                    return TypeRef((TypeReferenceHandle)parent);
                case HandleKind.TypeSpecification:
                    {
                        BlobReader blob = md.GetBlobReader(md.GetTypeSpecification((TypeSpecificationHandle)parent).Signature);
                        string decoded = new SignatureDecoder<string, object?>(this, md, null).DecodeType(ref blob);
                        int lt = decoded.IndexOf('<', StringComparison.Ordinal);
                        return lt < 0 ? decoded : decoded[..lt];
                    }

                default:
                    return null;
            }
        }

        public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) => TypeDef(handle);
        public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) => TypeRef(handle);
        public string GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind) => Parent(handle) ?? "?";
        public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode.ToString();
        public string GetSZArrayType(string elementType) => elementType + "[]";
        public string GetArrayType(string elementType, ArrayShape shape) => elementType + "[" + new string(',', shape.Rank - 1) + "]";
        public string GetByReferenceType(string elementType) => elementType + "&";
        public string GetPointerType(string elementType) => elementType + "*";
        public string GetPinnedType(string elementType) => elementType;
        public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments) => genericType + "<" + string.Join(",", typeArguments) + ">";
        public string GetGenericMethodParameter(object? genericContext, int index) => "!!" + index;
        public string GetGenericTypeParameter(object? genericContext, int index) => "!" + index;
        public string GetFunctionPointerType(MethodSignature<string> signature) => "fnptr";
        public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) => unmodifiedType;
    }
}
