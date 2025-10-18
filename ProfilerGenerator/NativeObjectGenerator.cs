using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using ProfilerGenerator.Shared;

namespace ProfilerGenerator;

[Generator]
public class NativeObjectGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        GeneratorLogging.SetLogFilePath($"D:\\Source\\Logs\\{DateTimeOffset.Now.ToFileTime()}.log");

        try
        {
            GeneratorLogging.LogMessage($"[+] Start Initialize...");
            TryInitialize(context);
            GeneratorLogging.LogMessage($"[+] End Initialize...");
        }
        catch (System.Exception ex)
        {
            GeneratorLogging.LogMessage($"[-] Exception occurred in Initialize {ex.Message}");
            throw;
        }
    }

    private void TryInitialize(IncrementalGeneratorInitializationContext context)
    { 
        context.RegisterPostInitializationOutput(EmitAttribute);

        IncrementalValuesProvider<InterfaceDeclarationSyntax> interfacesProvider = context.SyntaxProvider.CreateSyntaxProvider(
            predicate: (SyntaxNode node, CancellationToken cancelToken) =>
            {
                if (node is InterfaceDeclarationSyntax interfaceDeclaration)
                {
                    foreach (var attrList in interfaceDeclaration.AttributeLists)
                    {
                        foreach (var attr in attrList.Attributes)
                        {
                            var name = attr.Name.ToString();
                            if (name.EndsWith("NativeObject") || name.EndsWith("NativeObjectAttribute"))
                                return true;
                        }
                    }
                }

                return false;
            },
            transform: (GeneratorSyntaxContext ctx, CancellationToken cancelToken) =>
            {
                //the transform is called only when the predicate returns true, so it can do a bit more heavyweight work but should mainly be about getting the data we want to work with later
                var classDeclaration = (InterfaceDeclarationSyntax)ctx.Node;
                return classDeclaration;
            });

        var combine = interfacesProvider.Combine(context.CompilationProvider);
        //next, we register the Source Output to call the Execute method so we can do something with these filtered items
        context.RegisterSourceOutput(combine, (sourceProductionContext, tuple) => Execute(tuple, sourceProductionContext));
    }

    private void EmitAttribute(IncrementalGeneratorPostInitializationContext context)
    {
        context.AddSource("NativeObjectAttribute.g.cs", """
        using System;

        [AttributeUsage(AttributeTargets.Interface, Inherited = false, AllowMultiple = false)]
        public class NativeObjectAttribute : Attribute { }
        """);

        GeneratorLogging.LogMessage($"[+] Add source NativeObjectAttribute.g.cs");
    }

    private void Execute((InterfaceDeclarationSyntax interfaceSyntax, Compilation compilation) tuple, SourceProductionContext context)
    {
        try
        {
            GeneratorLogging.LogMessage($"[+] Start Execute...");
            TryExecute(tuple, context);
            GeneratorLogging.LogMessage($"[+] End Execute...");
        }
        catch (System.Exception ex)
        {
            GeneratorLogging.LogMessage($"[-] Exception occurred in Execute:{ex.Message}");
        }
        finally
        {
            GeneratorLogging.EndLogging();
        }
    }

    private void TryExecute((InterfaceDeclarationSyntax interfaceSyntax, Compilation compilation) tuple, SourceProductionContext context)
    { 
        var sourceBuilder = new StringBuilder(
        """
        using System;
        using System.Runtime.InteropServices;

        namespace {namespace}
        {
            {visibility} unsafe class {typeName} : IDisposable
            {
                private {typeName}({interfaceName} implementation)
                {
                    const int delegateCount = {delegateCount};

                    var obj = (IntPtr*)NativeMemory.Alloc((nuint)2 + delegateCount, (nuint)IntPtr.Size);
        
                    var vtable = obj + 2;

                    *obj = (IntPtr)vtable;
        
                    var handle = GCHandle.Alloc(implementation);
                    *(obj + 1) = GCHandle.ToIntPtr(handle);

        {functionPointers}

                    Object = (IntPtr)obj;
                }

                public IntPtr Object { get; private set; }

                public static {typeName} Wrap({interfaceName} implementation) => new(implementation);

                public static implicit operator IntPtr({typeName} stub) => stub.Object;

                ~{typeName}()
                {
                    Dispose();
                }

                public void Dispose()
                {
                    if (Object != IntPtr.Zero)
                    {
                        NativeMemory.Free((void*)Object);
                        Object = IntPtr.Zero;
                    }

                    GC.SuppressFinalize(this);
                }

                private static class Exports
                {
        {exports}
                }
            }
        }
        """);

        var (interfaceSyntax, compilation) = tuple;
        var interfaceName = interfaceSyntax.Identifier.ToString();
        var typeName = $"{interfaceSyntax.Identifier}".Substring(1);
        GeneratorLogging.LogMessage($"[+] {typeName} class name and interface name {interfaceName}");
        var visibility = GetVisibility(interfaceSyntax.Modifiers);

        // To be filled later
        int delegateCount = 0;
        var exports = new StringBuilder();
        var functionPointers = new StringBuilder();

        var model = compilation.GetSemanticModel(interfaceSyntax.SyntaxTree);
        var ifaceSymbol = model.GetDeclaredSymbol(interfaceSyntax) ?? throw new InvalidOperationException("ifaceSymbol é nulo!");
        var methods = ifaceSymbol.GetMembers().OfType<IMethodSymbol>();
        GeneratorLogging.LogMessage($"[+] Found {methods.Count()} members in the {ifaceSymbol.Name} interface");


        foreach (var method in methods)
        {
            var parameterList = new StringBuilder();
            parameterList.Append("IntPtr* self");

            foreach (var parameter in method.Parameters)
            {
                var isPointer = parameter.RefKind == RefKind.None ? "" : "*";
                parameterList.Append($", {parameter.Type}{isPointer} __arg{parameter.Ordinal}");
            }

            exports.AppendLine($"            [UnmanagedCallersOnly]");
            exports.AppendLine($"            public static {method.ReturnType} {method.Name}({parameterList})");
            exports.AppendLine($"            {{");
            exports.AppendLine($"                var handle = GCHandle.FromIntPtr(*(self + 1));");
            exports.AppendLine($"                var obj = ({interfaceName})handle.Target;");
            exports.Append($"                ");

            if (!method.ReturnsVoid)
            {
                exports.Append("var result = ");
            }

            exports.Append($"obj.{method.Name}(");

            for (int i = 0; i < method.Parameters.Length; i++)
            {
                if (i > 0)
                {
                    exports.Append(", ");
                }

                if (method.Parameters[i].RefKind == RefKind.In)
                {
                    exports.Append($"*__arg{i}");
                }
                else if (method.Parameters[i].RefKind is RefKind.Out)
                {
                    exports.Append($"out var __local{i}");
                }
                else
                {
                    exports.Append($"__arg{i}");
                }
            }

            exports.AppendLine(");");

            for (int i = 0; i < method.Parameters.Length; i++)
            {
                if (method.Parameters[i].RefKind is RefKind.Out)
                {
                    exports.AppendLine($"                *__arg{i} = __local{i};");
                }
            }

            if (!method.ReturnsVoid)
            {
                exports.AppendLine($"                return result;");
            }

            exports.AppendLine($"            }}");

            exports.AppendLine();
            exports.AppendLine();

            var sourceArgsList = new StringBuilder();
            sourceArgsList.Append("IntPtr _");

            for (int i = 0; i < method.Parameters.Length; i++)
            {
                sourceArgsList.Append($", {method.Parameters[i].OriginalDefinition} a{i}");
            }

            functionPointers.Append($"            *(vtable + {delegateCount}) = (IntPtr)(delegate* unmanaged<IntPtr*");

            for (int i = 0; i < method.Parameters.Length; i++)
            {
                functionPointers.Append($", {method.Parameters[i].Type}");

                if (method.Parameters[i].RefKind != RefKind.None)
                {
                    functionPointers.Append("*");
                }
            }

            if (method.ReturnsVoid)
            {
                functionPointers.Append(", void");
            }
            else
            {
                functionPointers.Append($", {method.ReturnType}");
            }

            functionPointers.AppendLine($">)&Exports.{method.Name};");

            delegateCount++;
        }

        sourceBuilder.Replace("{typeName}", typeName);
        sourceBuilder.Replace("{namespace}", ifaceSymbol.ContainingNamespace?.Name ?? "ProfilerGenerator");
        sourceBuilder.Replace("{visibility}", visibility);
        sourceBuilder.Replace("{exports}", exports.ToString());
        sourceBuilder.Replace("{interfaceName}", interfaceName);
        sourceBuilder.Replace("{delegateCount}", delegateCount.ToString());
        sourceBuilder.Replace("{functionPointers}", functionPointers.ToString());

        var filename = $"{ifaceSymbol.ContainingNamespace?.Name ?? "_"}.{typeName}.g.cs";
        var content = sourceBuilder.ToString();

        context.AddSource(filename, content);
        GeneratorLogging.Save($"D:\\Source\\Logs\\{filename}", content);
        GeneratorLogging.LogMessage(@$"[+] Add source {filename}");   
    }

    private static string GetVisibility(SyntaxTokenList modifiers)
    {
        if (modifiers.Any(m => m.IsKind(SyntaxKind.PublicKeyword)))
            return "public";
        else if (modifiers.Any(m => m.IsKind(SyntaxKind.InternalKeyword)))
            return "internal";
        else if (modifiers.Any(m => m.IsKind(SyntaxKind.ProtectedKeyword)))
            return "protected";
        else if (modifiers.Any(m => m.IsKind(SyntaxKind.PrivateKeyword)))
            return "private";
        else
            return "internal";
    }

    
}
