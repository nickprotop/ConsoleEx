// Compiles the C# examples in the documentation, the AI skill and the templates' notes against the library in this repository.
//
//   dotnet run --project site/check -- .
//
// An example that begins with its using lines is meant to be pasted, so it has to compile with those lines and
// nothing else. A shorter one is read together with the text around it: it gets every namespace of the library,
// and may use names that were introduced earlier. What neither may do is use something the library does not have.
//
// An example that cannot be compiled on purpose says so on its fence: ```csharp nocheck

using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

string root = Path.GetFullPath(args.Length > 0 ? args[0] : ".");
var library = typeof(SharpConsoleUI.Window).Assembly.GetExportedTypes();
var libraryNames = library.Select(type => type.Name.Split('`')[0]).ToHashSet();
string libraryUsings = string.Concat(library.Select(type => type.Namespace).Distinct().Select(name => $"using {name}; "));

var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
	.Split(Path.PathSeparator)
	.Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
	.ToList();

// What a new console project gets by itself.
var implicitUsings = CSharpSyntaxTree.ParseText(string.Concat(
	new[] { "System", "System.Collections.Generic", "System.IO", "System.Linq", "System.Net.Http", "System.Threading", "System.Threading.Tasks" }
		.Select(name => $"global using {name}; ")));

var files = new[] { "README.md", "SharpConsoleUI/nuget.md" }
	.Concat(new[] { "docs", "skills", "templates" }
		.SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), "*.md", SearchOption.AllDirectories))
		.Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
		.Where(path => !path.Contains("/superpowers/") && !path.Contains("/docfx/"))
		.Order());

int complete = 0, fragments = 0, unreadable = 0, wrong = 0;

foreach (string file in files)
{
	string text = File.ReadAllText(Path.Combine(root, file));

	foreach (Match match in Regex.Matches(text, @"^[ \t]*```(?:csharp|cs)([^\n]*)\n(.*?)^[ \t]*```", RegexOptions.Singleline | RegexOptions.Multiline))
	{
		if (match.Groups[1].Value.Contains("nocheck")) continue;

		// The lines a file-based program starts with are not C#.
		string code = Regex.Replace(match.Groups[2].Value, @"^#[:!].*$", "", RegexOptions.Multiline);
		bool isComplete = Regex.IsMatch(code, @"^using SharpConsoleUI", RegexOptions.Multiline);

		if (!isComplete && CSharpSyntaxTree.ParseText(code).GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error))
		{
			unreadable++; // a signature, or something left out with dots
			continue;
		}

		if (isComplete) complete++;
		else fragments++;

		var found = Compile(isComplete ? code : libraryUsings + code).ToList();

		// With one name unknown, the compiler guesses at the rest of its line.
		var guessed = found.Where(ComesFromEarlier).Select(LineOf).ToHashSet();
		var errors = found
			.Where(error => !ComesFromEarlier(error) && (isComplete || Misleads(error) && !guessed.Contains(LineOf(error))))
			.ToList();
		if (errors.Count == 0) continue;

		wrong++;
		int fence = text[..match.Index].Count(c => c == '\n') + 1;
		foreach (var error in errors.DistinctBy(error => error.GetMessage()).Take(5))
		{
			// The example's first line is the one after the fence.
			int line = fence + 1 + LineOf(error);
			Console.WriteLine(Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true"
				? $"::error file={file},line={line}::{error.GetMessage()}"
				: $"{file}:{line}: {error.GetMessage()}");
		}
	}
}

Console.WriteLine($"{complete} complete examples and {fragments} shorter ones compiled, {unreadable} are not whole statements, {wrong} wrong");
return wrong == 0 ? 0 : 1;

int LineOf(Diagnostic error) => error.Location.GetLineSpan().StartLinePosition.Line;

IEnumerable<Diagnostic> Compile(string code)
{
	var tree = CSharpSyntaxTree.ParseText(code);
	bool isProgram = tree.GetCompilationUnitRoot().Members.Any(member => member is GlobalStatementSyntax);
	return CSharpCompilation.Create("example", [implicitUsings, tree], references, new CSharpCompilationOptions(
			isProgram ? OutputKind.ConsoleApplication : OutputKind.DynamicallyLinkedLibrary,
			nullableContextOptions: NullableContextOptions.Enable,
			allowUnsafe: true))
		.GetDiagnostics()
		.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
}

// A shorter example may list signatures or alternatives, and leave the rest of a class out. It may not call what is
// not there: a member, a parameter, an overload, or something to override.
bool Misleads(Diagnostic error) => !error.GetMessage().Contains("<invalid-global-code>") && !error.GetMessage().Contains("'var") && error.Id is
	"CS0117" or "CS1061" or "CS1929" or "CS0122"                              // no such member, or not public
	or "CS1501" or "CS1503" or "CS1729" or "CS1739" or "CS7036" or "CS1593"   // does not fit the parameters
	or "CS0115" or "CS0506" or "CS1715" or "CS0508"                           // nothing like it to override
	or "CS0029" or "CS0200" or "CS0070" or "CS1955";                          // wrong type, read-only, not callable

// An unknown name is taken for one from an earlier example, unless the library has it: then a using is missing.
bool ComesFromEarlier(Diagnostic error)
{
	if (error.Id is not ("CS0103" or "CS0246" or "CS0234")) return false;
	string name = Regex.Match(error.GetMessage(), @"name '(\w+)").Groups[1].Value;
	return !libraryNames.Contains(name);
}
