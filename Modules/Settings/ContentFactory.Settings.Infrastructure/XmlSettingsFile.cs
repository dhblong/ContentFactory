using System.Text;
using System.Xml;
using System.Xml.Linq;
using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Settings.Domain;

namespace ContentFactory.Settings.Infrastructure;

/// <summary>
/// config.xml: &lt;ContentFactory&gt;&lt;Section&gt;&lt;Key&gt;&lt;![CDATA[value]]&gt;&lt;/Key&gt;… Plain text, no encryption.
/// Values are exposed flat as "Section:Key".
/// </summary>
public sealed class XmlSettingsFile(string path)
{
    public const string RootElement = "ContentFactory";

    private const string CDataEnd = "]]>";

    private static readonly XmlWriterSettings WriterSettings = new()
    {
        Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
        Indent = true,
    };

    private readonly Lock _gate = new();
    private XDocument _document = NewDocument();
    private bool _broken;
    private bool _unreadable;

    public string Path { get; } = path;

    public IReadOnlyDictionary<string, string> Values { get; private set; } = new Dictionary<string, string>();

    /// <summary>Why the existing file could not be read; null when it was read or does not exist.</summary>
    public string? LoadError { get; private set; }

    public event Action? Changed;

    public void Load()
    {
        lock (_gate)
        {
            LoadCore();
        }
    }

    private void LoadCore()
    {
        _broken = false;
        _unreadable = false;
        LoadError = null;
        _document = NewDocument();

        if (File.Exists(Path))
        {
            try
            {
                var loaded = XDocument.Load(Path);
                if (loaded.Root?.Name.LocalName != RootElement)
                {
                    throw new XmlException($"Phần tử gốc phải là <{RootElement}>.");
                }

                _document = loaded;
            }
            catch (XmlException ex)
            {
                // Invalid content: the next save replaces it, keeping a .bak copy.
                _broken = true;
                LoadError = $"Không đọc được {System.IO.Path.GetFileName(Path)}: {ex.Message}";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Possibly a temporary lock: never overwrite a file whose content we have not seen.
                _unreadable = true;
                LoadError = $"Không đọc được {System.IO.Path.GetFileName(Path)}: {ex.Message}";
            }
        }

        Values = Flatten(_document);
    }

    /// <summary>Sets the given keys of one section, keeping every other key and section. All-or-nothing.</summary>
    public Result SaveSection(string section, IReadOnlyDictionary<string, string> values)
    {
        XmlConvert.VerifyName(section);
        foreach (var (key, value) in values)
        {
            XmlConvert.VerifyName(key);
            if (!IsXmlText(value))
            {
                return Result.Failure(SettingsErrors.InvalidCharacters($"{section}:{key}"));
            }
        }

        return Mutate(document =>
        {
            var sections = document.Root!.Elements().Where(e => NameIs(e, section)).ToList();
            var target = sections.FirstOrDefault();
            if (target is null)
            {
                target = new XElement(section);
                document.Root.Add(target);
            }

            // Hand edits may repeat a key or differ in case; reading is case-insensitive and takes the last,
            // so leave exactly one element per key.
            foreach (var (key, value) in values)
            {
                var matches = sections.SelectMany(s => s.Elements().Where(e => NameIs(e, key))).ToList();
                var element = matches.FirstOrDefault(m => m.Parent == target);
                matches.Where(m => m != element).Remove();
                if (element is null)
                {
                    element = new XElement(key);
                    target.Add(element);
                }

                element.Name = key;
                element.ReplaceNodes(ToCData(value));
            }
        });
    }

    /// <summary>Replaces a whole list section (&lt;Section&gt;&lt;Item&gt;…&lt;/Item&gt;…), read back as "Section:{index}:Key". All-or-nothing.</summary>
    public Result SaveList(string section, string itemElement, IReadOnlyList<IReadOnlyDictionary<string, string>> items)
    {
        XmlConvert.VerifyName(section);
        XmlConvert.VerifyName(itemElement);
        for (var i = 0; i < items.Count; i++)
        {
            foreach (var (key, value) in items[i])
            {
                XmlConvert.VerifyName(key);
                if (!IsXmlText(value))
                {
                    return Result.Failure(SettingsErrors.InvalidCharacters($"{section}:{i}:{key}"));
                }
            }
        }

        return Mutate(document =>
        {
            var replacement = new XElement(
                section,
                items.Select(item => new XElement(itemElement, item.Select(pair => new XElement(pair.Key, ToCData(pair.Value))))));
            var existing = document.Root!.Elements().Where(e => NameIs(e, section)).ToList();
            if (existing.Count == 0)
            {
                document.Root.Add(replacement);
                return;
            }

            existing[0].ReplaceWith(replacement);
            existing.Skip(1).Remove();
        });
    }

    // Applies a change to a copy of the document, writes it atomically, then publishes it.
    private Result Mutate(Action<XDocument> change)
    {
        lock (_gate)
        {
            if (_unreadable)
            {
                LoadCore();
                if (_unreadable)
                {
                    return Result.Failure(SettingsErrors.WriteFailed(LoadError!));
                }
            }

            var document = new XDocument(_document);
            change(document);

            try
            {
                Write(document);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return Result.Failure(SettingsErrors.WriteFailed(ex.Message));
            }

            _document = document;
            _broken = false;
            LoadError = null;
            Values = Flatten(document);
        }

        Changed?.Invoke();
        return Result.Success();
    }

    private void Write(XDocument document)
    {
        if (_broken && File.Exists(Path))
        {
            File.Copy(Path, Path + ".bak", overwrite: true);
        }

        var temp = Path + ".tmp";
        try
        {
            using (var writer = XmlWriter.Create(temp, WriterSettings))
            {
                document.Save(writer);
            }

            File.Move(temp, Path, overwrite: true);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    // "]]>" cannot appear inside one CDATA section: end it after "]]" and start the next with ">".
    private static IEnumerable<XCData> ToCData(string value)
    {
        var parts = value.Split(CDataEnd);
        for (var i = 0; i < parts.Length; i++)
        {
            yield return new XCData((i > 0 ? ">" : string.Empty) + parts[i] + (i < parts.Length - 1 ? "]]" : string.Empty));
        }
    }

    // XmlConvert accepts lone surrogates, which the writer then cannot encode; check pairs explicitly.
    private static bool IsXmlText(string value)
    {
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (char.IsHighSurrogate(c) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
            {
                i++;
            }
            else if (char.IsSurrogate(c) || !XmlConvert.IsXmlChar(c))
            {
                return false;
            }
        }

        return true;
    }

    // A child with child elements is a list item: "Section:{index}:Key"; otherwise "Section:Key".
    private static Dictionary<string, string> Flatten(XDocument document) =>
        document.Root!.Elements()
            .SelectMany(FlattenSection)
            .GroupBy(pair => pair.Item1, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Last().Item2, StringComparer.OrdinalIgnoreCase);

    private static IEnumerable<(string, string)> FlattenSection(XElement section)
    {
        var name = section.Name.LocalName;
        var index = 0;
        foreach (var child in section.Elements())
        {
            if (child.HasElements)
            {
                foreach (var key in child.Elements())
                {
                    yield return ($"{name}:{index}:{key.Name.LocalName}", Read(key));
                }

                index++;
            }
            else
            {
                yield return ($"{name}:{child.Name.LocalName}", Read(child));
            }
        }
    }

    // CDATA values are taken verbatim (ignoring indentation around them); hand-typed plain text is trimmed.
    private static string Read(XElement element)
    {
        var cdata = element.Nodes().OfType<XCData>().ToList();
        return cdata.Count > 0 ? string.Concat(cdata.Select(c => c.Value)) : element.Value.Trim();
    }

    private static bool NameIs(XElement element, string name) =>
        string.Equals(element.Name.LocalName, name, StringComparison.OrdinalIgnoreCase);

    private static XDocument NewDocument() => new(new XElement(RootElement));
}
