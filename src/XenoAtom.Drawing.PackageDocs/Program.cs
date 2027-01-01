// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using XenoAtom.Drawing.PackageDocs;

// write <assembly> <references> <new file>   Writes the XML docs beside the assembly again, with only what others can use.
// check <assembly> <references> <package>    Looks at the XML docs in the package.
// <references> is a file with a path in each line. Each problem is an error of MSBuild.
var (command, assembly, references, target) = (args[0], args[1], args[2], args[3]);
var filter = new DocsFilter(MetadataReference.CreateFromFile(assembly), File.ReadLines(references).Select(static path => MetadataReference.CreateFromFile(path)));
var source = Path.ChangeExtension(assembly, ".xml");
XDocument docs;
if (command == "write")
{
    docs = XDocument.Load(source, LoadOptions.PreserveWhitespace);
    filter.RemoveHidden(docs);
}
else
{
    source = target;
    using var package = ZipFile.OpenRead(target);
    var name = Path.GetFileNameWithoutExtension(assembly) + ".xml";
    if (package.Entries.SingleOrDefault(entry => entry.FullName.StartsWith("lib/", StringComparison.Ordinal) && entry.Name == name) is not { } entry)
    {
        Console.Error.WriteLine($"{target}: error XAD0001: The package has no {name}.");
        return 1;
    }

    using var stream = entry.Open();
    docs = XDocument.Load(stream);
}

var problems = filter.FindProblems(docs).ToArray();
foreach (var problem in problems)
{
    Console.Error.WriteLine($"{source}: error XAD0002: {problem}");
}

if (problems.Length > 0)
{
    return 1;
}

if (command == "write")
{
    using var writer = XmlWriter.Create(target, new XmlWriterSettings { Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), NewLineHandling = NewLineHandling.None });
    docs.Save(writer);
}

return 0;
