#:package Microsoft.CodeAnalysis.CSharp@4.14.0
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// Cyclomatic complexity, McCabe: 1 + decision points. Run it from the repo root:
//   dotnet run scripts/Measure-Complexity.cs -- src
// It reads the source, so it needs no build output and no Sonar token.
// Decision points: if, case label, switch arm, while, do, for, foreach, catch,
// conditional expression (?:), &&, ||, ??, ??=.
var files = args.SelectMany(a => Directory.Exists(a)
    ? Directory.EnumerateFiles(a, "*.cs", SearchOption.AllDirectories)
        .Where(p => !p.Contains("/obj/") && !p.Contains("/bin/"))
    : new[] { a });

var rows = new List<(string File, int Line, string Method, int Score)>();
foreach (var file in files)
{
    var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file));
    var root = tree.GetRoot();
    foreach (var node in root.DescendantNodes().OfType<BaseMethodDeclarationSyntax>())
    {
        var name = node switch
        {
            MethodDeclarationSyntax m => m.Identifier.Text,
            ConstructorDeclarationSyntax c => c.Identifier.Text,
            _ => node.Kind().ToString()
        };
        var body = (SyntaxNode?)node.Body ?? node.ExpressionBody;
        if (body is null) continue;
        var score = 1 + body.DescendantNodes().Count(n => n switch
        {
            IfStatementSyntax => true,
            CaseSwitchLabelSyntax => true,
            CasePatternSwitchLabelSyntax => true,
            SwitchExpressionArmSyntax => true,
            WhileStatementSyntax => true,
            DoStatementSyntax => true,
            ForStatementSyntax => true,
            ForEachStatementSyntax => true,
            CatchClauseSyntax => true,
            ConditionalExpressionSyntax => true,
            BinaryExpressionSyntax b => b.IsKind(SyntaxKind.LogicalAndExpression)
                || b.IsKind(SyntaxKind.LogicalOrExpression)
                || b.IsKind(SyntaxKind.CoalesceExpression),
            AssignmentExpressionSyntax a => a.IsKind(SyntaxKind.CoalesceAssignmentExpression),
            _ => false
        });
        var line = node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
        rows.Add((Path.GetFileName(file), line, name, score));
    }
}

foreach (var r in rows.OrderByDescending(r => r.Score).Take(int.Parse(Environment.GetEnvironmentVariable("TOP") ?? "40")))
    Console.WriteLine($"{r.Score,4}  {r.File}:{r.Line}  {r.Method}");
