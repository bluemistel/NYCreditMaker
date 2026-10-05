using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Resources;

namespace MaterialManager.Core;

public sealed record PluginTypeInfo(string TypeFullName, string? DisplayName, string? AuthorName, string? ContentId);

public sealed record PluginAssemblyInfo(string AssemblyName, string? DllPath, IReadOnlyDictionary<string, PluginTypeInfo> Types)
{
    public string? AuthorName => Types.Values.Select(t => t.AuthorName).FirstOrDefault(a => !string.IsNullOrEmpty(a));
    public string? ContentId => Types.Values.Select(t => t.ContentId).FirstOrDefault(a => !string.IsNullOrEmpty(a));
}

/// <summary>
/// プラグイン DLL の [PluginDetails(AuthorName, ContentId)] と [VideoEffect(名前)] を、
/// DLL をロードせずにメタデータだけで読む。YMM4 の使用素材一覧と同じ情報源。
/// 説明動画の有無は作者次第なので、ContentId が無いことも普通にある。
/// </summary>
public sealed class PluginDetailsReader
{
    readonly Dictionary<string, string> dllIndex = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, PluginAssemblyInfo> cache = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="ymm4Directory">null（YMM4 が見つからない）ならプラグインの情報は無し</param>
    public PluginDetailsReader(string? ymm4Directory)
    {
        if (ymm4Directory is null) return;
        var pluginDir = Path.Combine(ymm4Directory, "user", "plugin");
        if (!Directory.Exists(pluginDir)) return;
        foreach (var dll in Directory.EnumerateFiles(pluginDir, "*.dll", SearchOption.AllDirectories))
            dllIndex.TryAdd(Path.GetFileNameWithoutExtension(dll), dll);
    }

    public PluginAssemblyInfo Read(string assemblyName)
    {
        if (cache.TryGetValue(assemblyName, out var info)) return info;
        var dll = dllIndex.GetValueOrDefault(assemblyName);
        var types = new Dictionary<string, PluginTypeInfo>(StringComparer.Ordinal);
        if (dll is not null)
        {
            try { ReadTypes(dll, types); }
            catch (Exception ex) when (ex is BadImageFormatException or IOException or InvalidOperationException) { }
        }
        return cache[assemblyName] = new PluginAssemblyInfo(assemblyName, dll, types);
    }

    static void ReadTypes(string dll, Dictionary<string, PluginTypeInfo> types)
    {
        using var fs = File.OpenRead(dll);
        using var pe = new PEReader(fs);
        if (!pe.HasMetadata) return;
        var md = pe.GetMetadataReader();
        var provider = new StringTypeProvider();
        var resourceCache = new Dictionary<string, Dictionary<string, string>?>();

        foreach (var th in md.TypeDefinitions)
        {
            var td = md.GetTypeDefinition(th);
            var fullName = FullName(md, td);
            string? display = null, author = null, contentId = null;

            foreach (var ah in td.GetCustomAttributes())
            {
                var attr = md.GetCustomAttribute(ah);
                var attrName = AttributeTypeName(md, attr);
                if (attrName is not ("PluginDetailsAttribute" or "VideoEffectAttribute" or "AudioEffectAttribute")) continue;

                CustomAttributeValue<string> value;
                try { value = attr.DecodeValue(provider); }
                catch (Exception ex) when (ex is BadImageFormatException or ArgumentException or InvalidOperationException) { continue; }

                if (attrName == "PluginDetailsAttribute")
                {
                    author = Named(value, "AuthorName") ?? author;
                    contentId = Named(value, "ContentId") ?? contentId;
                }
                else
                {
                    var name = value.FixedArguments.Length > 0 ? value.FixedArguments[0].Value as string : null;
                    // ResourceType 指定時、名前はリソースキー（多言語対応プラグイン）
                    if (name is not null && Named(value, "ResourceType") is { } resType)
                        name = LookupResource(pe, md, resType, name, resourceCache) ?? name;
                    display = name;
                }
            }
            if (display is not null || author is not null || contentId is not null)
                types[fullName] = new PluginTypeInfo(fullName, display, author, contentId);
        }
    }

    static string? Named(CustomAttributeValue<string> value, string name) =>
        value.NamedArguments.Where(a => a.Name == name).Select(a => a.Value?.ToString()).FirstOrDefault(v => !string.IsNullOrEmpty(v));

    static string FullName(MetadataReader md, TypeDefinition td)
    {
        var ns = md.GetString(td.Namespace);
        var name = md.GetString(td.Name);
        if (td.GetDeclaringType() is { IsNil: false } parent)
            return FullName(md, md.GetTypeDefinition(parent)) + "+" + name;
        return ns.Length > 0 ? ns + "." + name : name;
    }

    static string? AttributeTypeName(MetadataReader md, CustomAttribute attr)
    {
        EntityHandle parent;
        if (attr.Constructor.Kind == HandleKind.MemberReference)
            parent = md.GetMemberReference((MemberReferenceHandle)attr.Constructor).Parent;
        else if (attr.Constructor.Kind == HandleKind.MethodDefinition)
            parent = md.GetMethodDefinition((MethodDefinitionHandle)attr.Constructor).GetDeclaringType();
        else return null;

        return parent.Kind switch
        {
            HandleKind.TypeReference => md.GetString(md.GetTypeReference((TypeReferenceHandle)parent).Name),
            HandleKind.TypeDefinition => md.GetString(md.GetTypeDefinition((TypeDefinitionHandle)parent).Name),
            _ => null,
        };
    }

    /// <summary>埋め込みリソース "{型名}.resources"（既定言語）から文字列を引く</summary>
    static string? LookupResource(PEReader pe, MetadataReader md, string resourceType, string key,
        Dictionary<string, Dictionary<string, string>?> cache)
    {
        // "Namespace.Texts, Assembly, Version=..." の形で来ることがある
        var typeName = resourceType.Split(',')[0].Trim();
        if (!cache.TryGetValue(typeName, out var table))
        {
            table = null;
            var resName = typeName + ".resources";
            foreach (var rh in md.ManifestResources)
            {
                var res = md.GetManifestResource(rh);
                if (!res.Implementation.IsNil || md.GetString(res.Name) != resName) continue;
                var dir = pe.PEHeaders.CorHeader!.ResourcesDirectory;
                var block = pe.GetSectionData(dir.RelativeVirtualAddress);
                var br = block.GetReader();
                br.Offset = (int)res.Offset;
                var len = br.ReadInt32();
                var bytes = br.ReadBytes(len);
                table = [];
                using var rr = new ResourceReader(new MemoryStream(bytes));
                var en = rr.GetEnumerator();
                while (en.MoveNext())
                {
                    if (en.Key is string k && en.Value is string v) table[k] = v;
                }
                break;
            }
            cache[typeName] = table;
        }
        return table?.GetValueOrDefault(key);
    }

    /// <summary>属性引数のデコード用。型は名前の文字列として扱う</summary>
    sealed class StringTypeProvider : ICustomAttributeTypeProvider<string>
    {
        public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode.ToString();
        public string GetSystemType() => "System.Type";
        public string GetSZArrayType(string elementType) => elementType + "[]";
        public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) =>
            FullName(reader, reader.GetTypeDefinition(handle));
        public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
        {
            var tr = reader.GetTypeReference(handle);
            var ns = reader.GetString(tr.Namespace);
            var name = reader.GetString(tr.Name);
            return ns.Length > 0 ? ns + "." + name : name;
        }
        public string GetTypeFromSerializedName(string name) => name;
        // 属性引数の enum はほぼ int なので Int32 とみなす
        public PrimitiveTypeCode GetUnderlyingEnumType(string type) => PrimitiveTypeCode.Int32;
        public bool IsSystemType(string type) => type == "System.Type";
    }
}
