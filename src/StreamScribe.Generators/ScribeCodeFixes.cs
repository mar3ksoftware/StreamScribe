using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace StreamScribe.Generators;

/// <summary>
/// Code fix for <c>SS1010</c>: adds the missing <c>partial</c> modifier to the
/// flagged type and any non-partial containing types, enabling source generation.
/// </summary>
// Note: no [Shared] attribute on purpose — System.Composition is not referenced
// by this project, and a non-shared lifetime is fine for a code fix.
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(ScribeMakePartialFix))]
internal sealed class ScribeMakePartialFix : CodeFixProvider
{
    /// <summary>
    /// Gets the fixed diagnostic ID (<c>SS1010</c>).
    /// </summary>
    public sealed override ImmutableArray<string> FixableDiagnosticIds => ImmutableArray.Create("SS1010");

    /// <summary>
    /// Gets the fix-all provider. Not supported; returns <c>null</c>.
    /// </summary>
    /// <returns>Always <c>null</c>.</returns>
    public sealed override FixAllProvider? GetFixAllProvider()
    {
        return null;
    }

    /// <summary>
    /// Registers the "Make partial" fix when the target or its containers lack the modifier.
    /// </summary>
    /// <param name="context">The code fix context.</param>
    public sealed override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var diagnostic = context.Diagnostics.FirstOrDefault(static d => d.Id == "SS1010");
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (diagnostic is null || root is null)
        {
            return;
        }

        var node = root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true);
        var typeDecl = node.FirstAncestorOrSelf<TypeDeclarationSyntax>();
        if (typeDecl is null)
        {
            return;
        }

        var chain = new System.Collections.Generic.List<TypeDeclarationSyntax> { typeDecl };
        chain.AddRange(typeDecl.Ancestors().OfType<TypeDeclarationSyntax>());
        if (chain.All(static t => t.Modifiers.Any(static m => m.IsKind(SyntaxKind.PartialKeyword))))
        {
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create(
                "Make partial",
                ct => AddPartialAsync(context.Document, chain, ct),
                nameof(ScribeMakePartialFix)),
            diagnostic);
    }

    private static async Task<Document> AddPartialAsync(
        Document document,
        System.Collections.Generic.List<TypeDeclarationSyntax> chain,
        CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        if (root is null)
        {
            return document;
        }

        var replacements = new System.Collections.Generic.Dictionary<TypeDeclarationSyntax, TypeDeclarationSyntax>();
        foreach (var decl in chain)
        {
            if (!decl.Modifiers.Any(static m => m.IsKind(SyntaxKind.PartialKeyword)))
            {
                var partial = SyntaxFactory.Token(
                    default(SyntaxTriviaList),
                    SyntaxKind.PartialKeyword,
                    SyntaxFactory.TriviaList(SyntaxFactory.Space));
                replacements[decl] = decl.WithModifiers(decl.Modifiers.Add(partial));
            }
        }

        var updated = root.ReplaceNodes(
            replacements.Keys,
            (original, _) => replacements[original]);
        return document.WithSyntaxRoot(updated);
    }
}
