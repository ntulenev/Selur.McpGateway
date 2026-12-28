using System.Collections.Immutable;
using System.Xml.Linq;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Selur.Analyzers;

/// <summary>
/// Enforces source conventions across hand-written Selur code.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ProjectRules : DiagnosticAnalyzer
{
    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        [_documentation, _ordering, _logging,
            _configuration, _literal, _typeCount, _routes,
            _contracts, _responses, _decisions, _approvalReason, _finding];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var options = start.Options.AnalyzerConfigOptionsProvider.GlobalOptions;
            options.TryGetValue("build_property.IsTestProject", out var test);
            var tests = bool.TryParse(test, out var value) && value;
            start.RegisterSyntaxNodeAction(c => Member(c, tests),
                SyntaxKind.ClassDeclaration,
                SyntaxKind.StructDeclaration, SyntaxKind.RecordDeclaration,
                SyntaxKind.RecordStructDeclaration,
                SyntaxKind.InterfaceDeclaration, SyntaxKind.EnumDeclaration,
                SyntaxKind.DelegateDeclaration,
                SyntaxKind.MethodDeclaration, SyntaxKind.ConstructorDeclaration,
                SyntaxKind.OperatorDeclaration, SyntaxKind.ConversionOperatorDeclaration,
                SyntaxKind.PropertyDeclaration,
                SyntaxKind.IndexerDeclaration, SyntaxKind.EnumMemberDeclaration,
                SyntaxKind.FieldDeclaration, SyntaxKind.EventDeclaration,
                SyntaxKind.EventFieldDeclaration);
            start.RegisterSyntaxNodeAction(c => Dependencies(c, tests),
                SyntaxKind.IdentifierName, SyntaxKind.GenericName);
            start.RegisterSyntaxNodeAction(LoggerParameter, SyntaxKind.Parameter);
            if (!tests)
            {
                start.RegisterSyntaxNodeAction(Number,
                    SyntaxKind.NumericLiteralExpression);
                start.RegisterOperationAction(Route, OperationKind.Invocation);
                start.RegisterSymbolAction(Contract,
                    SymbolKind.Property, SymbolKind.Field);
                start.RegisterSymbolAction(CheckFinding,
                    SymbolKind.Method, SymbolKind.Property);
                start.RegisterSymbolAction(CheckApprovalReason,
                    SymbolKind.Method, SymbolKind.Property);
            }
        });
    }

    private static void Member(SyntaxNodeAnalysisContext context, bool tests)
    {
        var node = (MemberDeclarationSyntax)context.Node;
        if (node is BaseMethodDeclarationSyntax &&
            node.Parent is TypeDeclarationSyntax owner &&
            owner.Members.TakeWhile(m => m != node).Any(m => m is FieldDeclarationSyntax))
            Report(context, _ordering,
                "Place methods and constructors before fields and constants.");

        if (node is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax)
        {
            var firstType = node.SyntaxTree.GetRoot().DescendantNodes()
                .First(n => n is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax);
            if (node != firstType)
                Report(context, _typeCount, "Move this declaration to a separate file.");
        }
        if (tests)
            return;
        var docs = node.GetLeadingTrivia().Select(t => t.GetStructure())
            .OfType<DocumentationCommentTriviaSyntax>().LastOrDefault();
        var symbol = context.SemanticModel
            .GetDeclaredSymbol(node is BaseFieldDeclarationSyntax field
            ? field.Declaration.Variables.First() : (SyntaxNode)node);
        if (node is not (BaseTypeDeclarationSyntax or DelegateDeclarationSyntax) &&
            symbol?.DeclaredAccessibility is not (
                Accessibility.Public or Accessibility.Internal or
                Accessibility.ProtectedOrInternal) && docs is null)
            return;
        if (docs is null)
        {
            Report(context, _documentation, "Add XML documentation.");
            return;
        }

        var tree = node.SyntaxTree;
        var options = context.Options.AnalyzerConfigOptionsProvider.GetOptions(tree);
        options.TryGetValue("max_line_length", out var configured);
        var limit = int.TryParse(configured, out var length) ? length : DEFAULT_WIDTH;
        var lines = tree.GetText().Lines;
        var declaration = lines.GetLineFromPosition(node.SpanStart);
        var indent = declaration.ToString().Substring(0,
            node.SpanStart - declaration.Start);
        var first = lines.GetLineFromPosition(docs.SpanStart).LineNumber;
        var content = new List<string>();
        foreach (var line in lines.Skip(first).Take(declaration.LineNumber - first))
        {
            var text = line.ToString();
            if (!text.StartsWith(indent + PREFIX, StringComparison.Ordinal) ||
                text.Length > limit)
            {
                Report(context, _documentation,
                    $"Align /// with the declaration and stay within {limit} columns.");
                return;
            }
            content.Add(text.Substring(indent.Length + PREFIX.Length).Trim());
        }
        foreach (var tag in docs.DescendantNodes().OfType<XmlElementSyntax>())
        {
            var span = tag.GetLocation().GetLineSpan();
            string Markup(int index)
            {
                return lines[index].ToString().Trim().Substring(PREFIX.Length).Trim();
            }

            if (span.StartLinePosition.Line == span.EndLinePosition.Line ||
                (Markup(span.StartLinePosition.Line) != tag.StartTag.ToString()
                || Markup(span.EndLinePosition.Line) != tag.EndTag.ToString()))
                Report(context, _documentation, "Put paired XML tags on separate lines.");
        }
        XElement xml;
        try
        {
            xml = XElement.Parse("<doc>" + string.Join("\n", content) + "</doc>");
        }
        catch (System.Xml.XmlException)
        {
            Report(context, _documentation, "Invalid XML documentation.");
            return;
        }
        if (xml.Element("inheritdoc") != null && symbol is INamedTypeSymbol inherited &&
            (inherited.Interfaces.Length > 0 ||
                inherited.BaseType?.SpecialType == SpecialType.None))
            return;
        if (xml.Element("inheritdoc") != null &&
            symbol is { ContainingType: not null } method &&
            (method.IsOverride || method is IMethodSymbol
            {
                ExplicitInterfaceImplementations.Length: > 0
            } ||
             method.ContainingType.AllInterfaces
                 .SelectMany(i => i.GetMembers(method.Name))
                .Any(m => method.Equals(method.ContainingType
                    .FindImplementationForInterfaceMember(m),
                    SymbolEqualityComparer.Default))))
            return;
        if (string.IsNullOrWhiteSpace(xml.Element("summary")?.Value))
            Report(context, _documentation,
                "Provide a meaningful summary or inherit the contract.");
        var names = node.ChildNodes().OfType<BaseParameterListSyntax>()
            .SelectMany(p => p.Parameters).Select(p => p.Identifier.ValueText).ToList();
        foreach (var param in xml.Elements("param"))
            if (!names.Remove((string?)param.Attribute("name") ?? "") ||
                string.IsNullOrWhiteSpace(param.Value))
                Report(context, _documentation,
                    "Use a unique parameter name and nonempty description.");
        if (names.Count > 0)
            Report(context, _documentation,
                "Document parameters " + string.Join(", ", names));
    }

    private static void CheckFinding(SymbolAnalysisContext context)
    {
        const string audit = MODEL_NAMESPACE + ".Audit.";
        const string outcome = audit + "FindingOutcome";
        const string evidence = audit + "EvidenceReference";
        const string finding = audit + "Finding";
        const int outcomeIndex = 1;
        const int evidenceIndex = 2;
        if (context.Symbol is IPropertySymbol { Name: "Result" or "Evidence" } property &&
            property.ContainingType.ToDisplayString() == finding)
        {
            Validate(property, property.Type,
                property.Name == "Result" ? outcome : evidence);
        }
        else if (context.Symbol is IMethodSymbol { Name: "RecordFinding" } method &&
            method.Parameters.Length > evidenceIndex)
        {
            var result = method.Parameters[outcomeIndex];
            var reference = method.Parameters[evidenceIndex];
            Validate(result, result.Type, outcome);
            Validate(reference, reference.Type, evidence);
        }
        else if (context.Symbol is IMethodSymbol { Name: "LookupAsync" } lookup &&
            lookup.ContainingType.Name is "IAuditAdministration" or "AuditAdministration"
                or "IToolServer" or "ToolServer" or "RestAdapter")
        {
            Validate(lookup, lookup.ReturnType,
                "System.Threading.Tasks.Task<" + outcome + ">");
        }

        void Validate(ISymbol symbol, ITypeSymbol type, string expected)
        {
            if (type.ToDisplayString() != expected)
                context.ReportDiagnostic(Diagnostic.Create(_finding,
                    symbol.Locations.FirstOrDefault(),
                    $"Use {expected} for investigation findings."));
        }
    }

    private static void CheckApprovalReason(SymbolAnalysisContext context)
    {
        const string audit = MODEL_NAMESPACE + ".Audit.";
        const string approval = audit + "Approval";
        const string timeline = audit + "Timeline";
        const int reasonIndex = 2;
        var member = context.Symbol;
        if (member is IPropertySymbol { Name: "Reason" } property &&
            property.ContainingType.ToDisplayString() is approval or timeline)
        {
            Validate(property, property.Type);
        }
        else if (member is IMethodSymbol { Name: "Decide" } method &&
            method.Parameters.Length > reasonIndex &&
            method.Parameters[0].Type.ToDisplayString() == audit + "ApprovalId")
        {
            var reason = method.Parameters.FirstOrDefault(p => p.Name == "reason")
                ?? method.Parameters[reasonIndex];
            Validate(reason, reason.Type);
        }

        void Validate(ISymbol symbol, ITypeSymbol type)
        {
            if (type.WithNullableAnnotation(NullableAnnotation.None).ToDisplayString() !=
                audit + "ApprovalReason")
            {
                context.ReportDiagnostic(Diagnostic.Create(_approvalReason,
                    symbol.Locations.FirstOrDefault(),
                    "Keep ApprovalReason typed between the application and storage."));
            }
        }
    }

    private static void Contract(SymbolAnalysisContext context)
    {
        var member = context.Symbol;
        if (member.DeclaredAccessibility != Accessibility.Public || member.IsStatic ||
            !IsContract(member.ContainingNamespace.ToDisplayString()))
            return;

        var type = member is IPropertySymbol property
            ? property.Type
            : ((IFieldSymbol)member).Type;
        if (type.SpecialType == SpecialType.System_Boolean &&
            member.Name is "Approve" or "Review" or "Enabled" &&
            !member.ContainingType.Name.EndsWith("Response", StringComparison.Ordinal) &&
            member is IPropertySymbol { SetMethod: not null, IsRequired: false } &&
            !member.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() ==
                "System.Text.Json.Serialization.JsonRequiredAttribute"))
        {
            context.ReportDiagnostic(Diagnostic.Create(_decisions,
                member.Locations.FirstOrDefault(),
                $"Require an explicit {member.Name} decision with JsonRequired or required."));
        }
        if (ContainsModel(type))
            context.ReportDiagnostic(Diagnostic.Create(_contracts,
                member.Locations.FirstOrDefault(),
                "Map domain values to explicit transport members."));
    }

    private static bool ContainsModel(ITypeSymbol type) =>
        ContainsModel(type, new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default));

    private static bool IsContract(string ns) =>
        ns == CONTRACT_NAMESPACE ||
        ns.StartsWith(CONTRACT_NAMESPACE + ".", StringComparison.Ordinal);

    private static bool ContainsModel(ITypeSymbol type, HashSet<ITypeSymbol> visited)
    {
        if (type is IArrayTypeSymbol array)
            return ContainsModel(array.ElementType, visited);
        if (type is not INamedTypeSymbol named)
            return false;

        var ns = named.ContainingNamespace?.ToDisplayString() ?? "";
        if (ns == MODEL_NAMESPACE ||
            ns.StartsWith(MODEL_NAMESPACE + ".", StringComparison.Ordinal))
            return true;
        if (named.TypeArguments.Any(t => ContainsModel(t, visited)))
            return true;

        // Follow DTOs, including anonymous payloads and base records. Avoid expanding
        // framework implementation details and recursive generic member graphs.
        if (!named.IsAnonymousType && !IsContract(ns) &&
            !named.Locations.Any(location => location.IsInSource))
            return false;
        if (!visited.Add(named.OriginalDefinition))
            return false;
        try
        {
            if (named.BaseType is { } parent && ContainsModel(parent, visited))
                return true;
            foreach (var member in named.GetMembers())
            {
                if (member.IsStatic ||
                    member.DeclaredAccessibility != Accessibility.Public)
                    continue;
                var memberType = member switch
                {
                    IPropertySymbol { IsIndexer: false } property => property.Type,
                    IFieldSymbol field => field.Type,
                    _ => null
                };
                if (memberType != null && ContainsModel(memberType, visited))
                    return true;
            }
            return false;
        }
        finally
        {
            visited.Remove(named.OriginalDefinition);
        }
    }

    private static void Route(OperationAnalysisContext context)
    {
        var call = (IInvocationOperation)context.Operation;
        if (call.TargetMethod.ContainingType?.ToDisplayString() is
            "Microsoft.AspNetCore.Http.Results"
                or "Microsoft.AspNetCore.Http.TypedResults")
        {
            foreach (var argument in call.Arguments)
            {
                if (argument.Parameter?.Name is not ("value" or "data"))
                    continue;
                if (PayloadHasModel(argument.Value, context.CancellationToken))
                    ReportResponse(context, argument);
            }
            return;
        }
        if (call.TargetMethod.ContainingNamespace
            .ToDisplayString() != "Microsoft.AspNetCore.Builder" ||
            !call.TargetMethod.Name.StartsWith("Map", StringComparison.Ordinal))
            return;
        foreach (var argument in call.Arguments)
        {
            var value = Unwrap(argument.Value, context.CancellationToken);
            if (value is IDelegateCreationOperation creation)
                value = creation.Target;
            var handler = value switch
            {
                IAnonymousFunctionOperation lambda => lambda.Symbol,
                IMethodReferenceOperation reference => reference.Method,
                _ => (value.Type as INamedTypeSymbol)?.DelegateInvokeMethod
            };
            if (handler is null)
                continue;
            if (ContainsModel(handler.ReturnType) ||
                (value is IAnonymousFunctionOperation body &&
                    MayWrapPayload(handler.ReturnType) &&
                    ReturnsModel(body.Body, context.CancellationToken)))
                ReportResponse(context, argument);
            foreach (var parameter in handler.Parameters)
            {
                if (PermittedParameter(parameter.Type))
                    continue;
                context.ReportDiagnostic(Diagnostic.Create(
                    _routes, argument.Syntax.GetLocation(),
                    "Only application interfaces and transport contracts" +
                    " belong in a route handler."));
            }
        }
    }

    private static bool MayWrapPayload(ITypeSymbol? type) =>
        type?.SpecialType == SpecialType.System_Object ||
        type is IArrayTypeSymbol or INamedTypeSymbol { IsAnonymousType: true } ||
        (type is INamedTypeSymbol { IsGenericType: true } wrapper &&
            (IsTask(wrapper) || IsCollection(wrapper)));

    private static bool IsCollection(INamedTypeSymbol type) =>
        type.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T ||
        type.AllInterfaces.Any(contract => contract.OriginalDefinition.SpecialType ==
            SpecialType.System_Collections_Generic_IEnumerable_T);

    private static bool IsTask(INamedTypeSymbol type) =>
        type.Name is "Task" or "ValueTask" &&
        type.ContainingNamespace.ToDisplayString() == "System.Threading.Tasks";

    private static bool PayloadHasModel(
        IOperation result, CancellationToken token, HashSet<SyntaxNode>? seen = null)
    {
        token.ThrowIfCancellationRequested();
        var value = Unwrap(result, token);
        if (value.Type is { } type && ContainsModel(type))
            return true;
        seen ??= new();
        if (!seen.Add(value.Syntax))
            return false;

        // Only inspect values that can reach the wire. The condition, pattern
        // and switch input can legally read a model to compute a scalar response.
        return value switch
        {
            IAnonymousObjectCreationOperation projection =>
                projection.Initializers.OfType<ISimpleAssignmentOperation>()
                    .Any(member => PayloadHasModel(member.Value, token, seen)),
            ICollectionExpressionOperation collection =>
                collection.Elements.Any(item => PayloadHasModel(item, token, seen)),
            IObjectCreationOperation { Initializer: { } initializer } =>
                initializer.Initializers.OfType<IInvocationOperation>()
                    .Any(add => add.IsImplicit && add.TargetMethod.Name == "Add" &&
                        add.Arguments.Any(arg => PayloadHasModel(arg.Value, token, seen))),
            IArrayCreationOperation { Initializer: { } items } =>
                PayloadHasModel(items, token, seen),
            IArrayInitializerOperation elements =>
                elements.ElementValues.Any(item => PayloadHasModel(item, token, seen)),
            IInvocationOperation call when
                call.TargetMethod.Name == "FromResult" &&
                IsTask(call.TargetMethod.ContainingType) &&
                call.Arguments.Length == 1 =>
                    PayloadHasModel(call.Arguments[0].Value, token, seen),
            IConditionalOperation choice =>
                PayloadHasModel(choice.WhenTrue, token, seen) ||
                (choice.WhenFalse != null &&
                    PayloadHasModel(choice.WhenFalse, token, seen)),
            ISwitchExpressionOperation branches =>
                branches.Arms.Any(arm => PayloadHasModel(arm.Value, token, seen)),
            ICoalesceOperation fallback =>
                PayloadHasModel(fallback.Value, token, seen) ||
                PayloadHasModel(fallback.WhenNull, token, seen),
            _ => false
        };
    }

    private static bool ReturnsModel(IOperation operation, CancellationToken token)
    {
        if (operation is IAnonymousFunctionOperation or ILocalFunctionOperation)
            return false;
        if (operation is IReturnOperation { ReturnedValue: { } result })
            return PayloadHasModel(result, token);
        foreach (var child in operation.ChildOperations)
            if (ReturnsModel(child, token))
                return true;
        return false;
    }

    private static IOperation Unwrap(IOperation value, CancellationToken token)
    {
        HashSet<ILocalSymbol>? visited = null;
        while (true)
        {
            if (value is IConversionOperation { OperatorMethod: null } conversion)
            {
                value = conversion.Operand;
                continue;
            }
            if (value is not ILocalReferenceOperation reference ||
                (!MayWrapPayload(reference.Type) &&
                    reference.Type?.SpecialType != SpecialType.System_Delegate))
                return value;
            visited ??= new(SymbolEqualityComparer.Default);
            if (!visited.Add(reference.Local) ||
                InitialValue(reference, token) is not { } initial)
                return value;
            value = initial;
        }
    }

    private static IOperation? InitialValue(
        ILocalReferenceOperation reference, CancellationToken token)
    {
        var model = reference.SemanticModel;
        var syntax = reference.Local.DeclaringSyntaxReferences.FirstOrDefault();
        if (model == null || syntax?.SyntaxTree != model.SyntaxTree ||
            syntax.GetSyntax(token) is not VariableDeclaratorSyntax
            {
                Initializer.Value: { } initializer,
                Parent.Parent: LocalDeclarationStatementSyntax declaration
            } ||
            declaration.Parent is not BlockSyntax block ||
            declaration.Declaration.Variables.Count != 1)
            return null;

        var following = block.Statements.IndexOf(declaration) + 1;
        if (following >= block.Statements.Count)
            return null;
        var flow = model.AnalyzeDataFlow(
            block.Statements[following], block.Statements.Last());
        if (flow is not { Succeeded: true } ||
            flow.WrittenInside.Contains(reference.Local, SymbolEqualityComparer.Default))
            return null;
        return model.GetOperation(initializer, token);
    }

    private static void ReportResponse(
        OperationAnalysisContext context,
        IArgumentOperation argument) =>
        context.ReportDiagnostic(Diagnostic.Create(_responses,
            argument.Syntax.GetLocation(),
            "Map domain results to a response contract before returning them."));

    private static bool PermittedParameter(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol array)
            return PermittedParameter(array.ElementType);
        if (type is not INamedTypeSymbol named)
            return true;
        var ns = type.ContainingNamespace?.ToDisplayString() ?? "";
        if (ns.StartsWith("Selur.McpGateway", StringComparison.Ordinal) &&
            !IsContract(ns) &&
            !(ns == "Selur.McpGateway.Abstractions.Application" &&
                type.TypeKind == TypeKind.Interface))
            return false;
        return named.TypeArguments.All(PermittedParameter);
    }

    private static void LoggerParameter(SyntaxNodeAnalysisContext context)
    {
        var p = (ParameterSyntax)context.Node;
        if (context.SemanticModel
            .GetDeclaredSymbol(p) is not IParameterSymbol parameter ||
            parameter.Type.Name != "ILogger" ||
            parameter.Type.ContainingNamespace
                .ToDisplayString() != "Microsoft.Extensions.Logging")
            return;
        if (parameter.NullableAnnotation == NullableAnnotation.Annotated ||
            parameter.IsOptional)
            Report(context, _logging, "Require a non-nullable logger.");
        if (p.Parent?.Parent is TypeDeclarationSyntax)
            Report(context, _logging,
                "Use an explicit constructor to guard the logger before initialization.");
        if (p.Parent?.Parent is ConstructorDeclarationSyntax
            {
                Initializer: { } initializer
            } &&
            initializer.ArgumentList.Arguments.Any(a =>
                a.Expression.ToString() == parameter.Name))
            return;
        var owner = p.Parent is SimpleLambdaExpressionSyntax simple
            ? simple : p.Parent?.Parent;
        if (owner is not (BaseMethodDeclarationSyntax or LocalFunctionStatementSyntax
            or AnonymousFunctionExpressionSyntax)
            or BaseMethodDeclarationSyntax { Body: null, ExpressionBody: null }
            or LocalFunctionStatementSyntax { Body: null, ExpressionBody: null })
            return;
        var body = owner switch
        {
            BaseMethodDeclarationSyntax method => method.Body,
            LocalFunctionStatementSyntax local => local.Body,
            AnonymousFunctionExpressionSyntax anonymous => anonymous.Block,
            _ => null
        };
        bool IsGuard(ExpressionSyntax expression, out bool matches)
        {
            matches = false;
            if (expression is not InvocationExpressionSyntax call ||
                context.SemanticModel.GetSymbolInfo(call).Symbol is not IMethodSymbol
                { Name: "ThrowIfNull", ContainingType.Name: "ArgumentNullException" })
                return false;
            var argument = call.ArgumentList.Arguments.FirstOrDefault()?.Expression;
            matches = argument != null &&
                parameter.Equals(context.SemanticModel.GetSymbolInfo(argument).Symbol,
                    SymbolEqualityComparer.Default);
            return true;
        }

        if (owner is LambdaExpressionSyntax { ExpressionBody: { } expression } &&
            IsGuard(expression, out var guarded) && guarded)
            return;
        if (body != null)
            foreach (var statement in body.Statements)
            {
                if (statement is not ExpressionStatementSyntax invocation ||
                    !IsGuard(invocation.Expression, out var matches))
                    break;
                if (matches)
                    return;
            }
        Report(context, _logging,
            "Check the logger with ArgumentNullException.ThrowIfNull before use.");
    }

    private static void Dependencies(SyntaxNodeAnalysisContext context, bool tests)
    {
        var name = ((SimpleNameSyntax)context.Node).Identifier.ValueText;
        if (name is "NullLogger" or "NullLoggerFactory")
            Report(context, _logging,
                "Use a configured logger or an explicit test logger.");
        if (tests || name is not ("GetEnvironmentVariable"
            or "GetEnvironmentVariables" or "BindConfiguration" or
            "IConfiguration" or "IConfigurationSection" or "IConfigurationRoot" or
            "IConfigurationBuilder" or "GetConnectionString"
                or "GetChildren" or "AsEnumerable" or
            "ConfigurationManager" or "ConfigurationBuilder"
                or "ConfigurationBinder" or "GetSection" or
            "GetRequiredSection" or "GetValue" or "Bind" or "Get" or "Configuration"))
            return;
        var symbol = context.SemanticModel.GetSymbolInfo(context.Node).Symbol;
        var ns = symbol?.ContainingNamespace?.ToDisplayString();
        if (ns != "Microsoft.Extensions.Configuration" &&
            !(name == "BindConfiguration" &&
                ns == "Microsoft.Extensions.DependencyInjection") &&
            symbol?.ContainingType?.ToDisplayString() != "System.Environment" &&
            symbol is not IPropertySymbol { Type.Name: "IConfiguration" })
            return;
        var type = context.ContainingSymbol?.ContainingType;
        if (type?.ToDisplayString() is not ("Selur.McpGateway.Hosting.Composition" or
            "Selur.McpGateway.Hosting.ServiceCollectionExtensions"))
            Report(context, _configuration,
                "Read configuration only in the host or DI registration.");
    }

    private static void Number(SyntaxNodeAnalysisContext context)
    {
        if (context.Node.ToString() is "0" or "1" || context.Node.Ancestors().Any(n =>
            n is AttributeSyntax or EnumMemberDeclarationSyntax or ParameterSyntax
                or PropertyDeclarationSyntax { Initializer: not null } ||
            n is LocalDeclarationStatementSyntax local &&
            (local.Modifiers.Any(SyntaxKind.ConstKeyword) ||
                IsNamedLiteral(context.Node)) ||
            n is FieldDeclarationSyntax field &&
            (field.Modifiers.Any(SyntaxKind.ConstKeyword) ||
                field.Modifiers.Any(SyntaxKind.ReadOnlyKeyword))))
            return;
        Report(context, _literal, "Give the numeric value a descriptive name.");
    }

    private static bool IsNamedLiteral(SyntaxNode node)
    {
        if (node.Parent is PrefixUnaryExpressionSyntax unary &&
            (unary.IsKind(SyntaxKind.UnaryMinusExpression) ||
             unary.IsKind(SyntaxKind.UnaryPlusExpression)))
            node = unary;
        return node.Parent is EqualsValueClauseSyntax
        {
            Parent: VariableDeclaratorSyntax
        };
    }

    private static void Report(
        SyntaxNodeAnalysisContext c,
        DiagnosticDescriptor rule,
        string message) =>
        c.ReportDiagnostic(Diagnostic.Create(rule, c.Node.GetLocation(), message));

    private static DiagnosticDescriptor Rule(string id, string title) =>
        new(id, title, "{0}", "Selur", DiagnosticSeverity.Error, true);

    private const string CONTRACT_NAMESPACE = "Selur.McpGateway.Transport.Contracts";
    private const string MODEL_NAMESPACE = "Selur.McpGateway.Models";
    private static readonly DiagnosticDescriptor _contracts =
        Rule("SEL008", "Transport contract");
    private static readonly DiagnosticDescriptor _responses =
        Rule("SEL009", "HTTP response");
    private static readonly DiagnosticDescriptor _finding =
        Rule("SEL012", "Typed investigation findings");
    private static readonly DiagnosticDescriptor _approvalReason =
        Rule("SEL011", "Typed approval reason");
    private static readonly DiagnosticDescriptor _decisions =
        Rule("SEL010", "Explicit JSON decision");
    private static readonly DiagnosticDescriptor _routes =
        Rule("SEL007", "Route dependency");
    private static readonly DiagnosticDescriptor _typeCount =
        Rule("SEL006", "One type per file");
    private const int DEFAULT_WIDTH = 120;
    private const string PREFIX = "///";
    private static readonly DiagnosticDescriptor _documentation =
        Rule("SEL001", "XML documentation");
    private static readonly DiagnosticDescriptor _ordering =
        Rule("SEL002", "Field order");
    private static readonly DiagnosticDescriptor _logging =
        Rule("SEL003", "Logger dependency");
    private static readonly DiagnosticDescriptor _configuration =
        Rule("SEL004", "Configuration boundary");
    private static readonly DiagnosticDescriptor _literal =
        Rule("SEL005", "Numeric literal");
}
