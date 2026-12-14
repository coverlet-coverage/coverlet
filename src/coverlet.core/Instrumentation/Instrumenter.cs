// Copyright (c) Toni Solarin-Sodara
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Coverlet.Core.Abstractions;
using Coverlet.Core.Attributes;
using Coverlet.Core.Enums;
using Coverlet.Core.Helpers;
using Coverlet.Core.Instrumentation.Reachability;
using Coverlet.Core.Symbols;
using Microsoft.Extensions.FileSystemGlobbing;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;

namespace Coverlet.Core.Instrumentation
{
  internal enum InstrumentationPreflightStatus
  {
    Ready = 0,
    Locked,
    UnresolvableDependencies,
    UnknownError
  }

  internal struct InstrumentationPreflightResult
  {
    public InstrumentationPreflightStatus Status { get; }
    public string Reason { get; }

    public InstrumentationPreflightResult(InstrumentationPreflightStatus status, string reason)
    {
      Status = status;
      Reason = reason ?? string.Empty;
    }
  }

  internal class Instrumenter
  {
    private readonly string _module;
    private readonly string _identifier;
    private readonly ExcludedFilesHelper _excludedFilesHelper;
    private readonly CoverageParameters _parameters;
    private readonly string[] _excludedAttributes;
    private readonly bool _isCoreLibrary;
    private readonly ILogger _logger;
    private readonly IInstrumentationHelper _instrumentationHelper;
    private readonly IFileSystem _fileSystem;
    private readonly ISourceRootTranslator _sourceRootTranslator;
    private readonly ICecilSymbolHelper _cecilSymbolHelper;
    private readonly string[] _doesNotReturnAttributes;
    private readonly AssemblySearchType _excludeAssembliesWithoutSources;
    private InstrumenterResult _result;
    private FieldDefinition _customTrackerHitsArray;
    private FieldDefinition _customTrackerHitsFilePath;
    private FieldDefinition _customTrackerSingleHit;
    private FieldDefinition _customTrackerFlushHitFile;
    private ILProcessor _customTrackerClassConstructorIl;
    private TypeDefinition _customTrackerTypeDef;
    private MethodReference _customTrackerRegisterUnloadEventsMethod;
    private MethodReference _customTrackerRecordHitMethod;
    private List<string> _excludedSourceFiles;
    private readonly Dictionary<string, bool> _excludedDocumentCache = [];
    private List<string> _branchesInCompiledGeneratedClass;
    private List<(SequencePoint firstSequencePoint, SequencePoint lastSequencePoint)> _excludedMethodSections;
    private List<string> _excludedLambdaMethods;
    private ReachabilityHelper _reachabilityHelper;

    public bool SkipModule { get; set; }

    public Instrumenter(
        string module,
        string identifier,
        CoverageParameters parameters,
        ILogger logger,
        IInstrumentationHelper instrumentationHelper,
        IFileSystem fileSystem,
        ISourceRootTranslator sourceRootTranslator,
        ICecilSymbolHelper cecilSymbolHelper)
    {
      _module = module;
      _identifier = identifier;
      _parameters = parameters;
      _excludedFilesHelper = new ExcludedFilesHelper(parameters.ExcludedSourceFiles, logger);
      _excludedAttributes = PrepareAttributes(parameters.ExcludeAttributes, nameof(ExcludeFromCoverageAttribute), nameof(ExcludeFromCodeCoverageAttribute));
      _isCoreLibrary = Path.GetFileNameWithoutExtension(_module) == "System.Private.CoreLib";
      _logger = logger;
      _instrumentationHelper = instrumentationHelper;
      _fileSystem = fileSystem;
      _sourceRootTranslator = sourceRootTranslator;
      _cecilSymbolHelper = cecilSymbolHelper;
      _doesNotReturnAttributes = PrepareAttributes(parameters.DoesNotReturnAttributes);
      _excludeAssembliesWithoutSources = DetermineHeuristics(parameters.ExcludeAssembliesWithoutSources);
    }

    private static AssemblySearchType DetermineHeuristics(string parametersExcludeAssembliesWithoutSources)
    {
      if (Enum.TryParse(parametersExcludeAssembliesWithoutSources, true, out AssemblySearchType option))
      {
        return option;
      }
      return AssemblySearchType.MissingAll;
    }

    private static string[] PrepareAttributes(IEnumerable<string> providedAttrs, params string[] defaultAttrs)
    {
      return
          [.. (providedAttrs ?? [])
          // In case the attribute class ends in "Attribute", but it wasn't specified.
          // Both names are included (if it wasn't specified) because the attribute class might not actually end in the prefix.
          .SelectMany(a => a.EndsWith("Attribute") ? [a] : new[] { a, $"{a}Attribute" })
          // The default custom attributes used to exclude from coverage.
          .Union(defaultAttrs)];
    }

    public InstrumentationPreflightResult Preflight()
    {
      try
      {
        try
        {
          using Stream _ = _fileSystem.NewFileStream(_module, FileMode.Open, FileAccess.ReadWrite);
        }
        catch (IOException ex)
        {
          return new InstrumentationPreflightResult(InstrumentationPreflightStatus.Locked, ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
          return new InstrumentationPreflightResult(InstrumentationPreflightStatus.Locked, ex.Message);
        }

        if (!CanResolveModuleAssemblyReferences(out string reason))
        {
          return new InstrumentationPreflightResult(InstrumentationPreflightStatus.UnresolvableDependencies, reason);
        }

        return new InstrumentationPreflightResult(InstrumentationPreflightStatus.Ready, string.Empty);
      }
      catch (Exception ex)
      {
        return new InstrumentationPreflightResult(InstrumentationPreflightStatus.UnknownError, ex.Message);
      }
    }

    private bool CanResolveModuleAssemblyReferences(out string reason)
    {
      reason = string.Empty;

      using Stream stream = _fileSystem.NewFileStream(_module, FileMode.Open, FileAccess.Read);
      using var resolver = new NetstandardAwareAssemblyResolver(_module, _logger);
      resolver.AddSearchDirectory(Path.GetDirectoryName(_module));
      var parameters = new ReaderParameters { ReadSymbols = false, AssemblyResolver = resolver };

      using var module = ModuleDefinition.ReadModule(stream, parameters);

      foreach (AssemblyNameReference reference in module.AssemblyReferences)
      {
        try
        {
          resolver.Resolve(reference);
        }
        catch (Exception ex)
        {
          reason = $"Failed to resolve assembly reference '{reference.FullName}': {ex.Message}";
          _logger.LogVerbose($"Preflight unresolved reference '{reference.FullName}' for module '{_module}'.");
          return false;
        }
      }

      return true;
    }

    public bool CanInstrument() => CanInstrument(out _);

    /// <summary>
    /// Determines whether the module is eligible for instrumentation and, when not, exposes a
    /// human-readable reason (e.g. missing PDB, no local sources, probing exception). Used to give
    /// actionable diagnostics for silently-skipped modules.
    /// </summary>
    public bool CanInstrument(out string reason)
    {
      reason = string.Empty;
      try
      {
        if (_instrumentationHelper.HasPdb(_module, out bool embeddedPdb))
        {
          if (_excludeAssembliesWithoutSources.Equals(AssemblySearchType.None))
          {
            return true;
          }

          bool hasLocalSource = embeddedPdb
              ? _instrumentationHelper.EmbeddedPortablePdbHasLocalSource(_module, _excludeAssembliesWithoutSources)
              : _instrumentationHelper.PortablePdbHasLocalSource(_module, _excludeAssembliesWithoutSources);

          if (!hasLocalSource)
          {
            reason = $"Module has no local source documents matching heuristic '{_excludeAssembliesWithoutSources}' " +
                     $"({(embeddedPdb ? "embedded" : "portable")} PDB).";
          }

          return hasLocalSource;
        }
        else
        {
          reason = "Module has no PDB (or an unsupported PDB format) and cannot be instrumented.";
          return false;
        }
      }
      catch (Exception ex)
      {
        reason = $"Exception while probing module for instrumentation eligibility: {ex.GetType().Name}: {ex.Message}";
        _logger.LogWarning($"Unable to probe module for instrumentation eligibility: '{_module}'\n{ex}");
        return false;
      }
    }

    public InstrumenterResult Instrument()
    {
      string hitsFilePath = Path.Combine(
          Path.GetTempPath(),
          Path.GetFileNameWithoutExtension(_module) + "_" + _identifier
      );

      _result = new InstrumenterResult
      {
        Module = Path.GetFileNameWithoutExtension(_module),
        HitsFilePath = hitsFilePath,
        ModulePath = _module
      };

      InstrumentModule();

      if (_excludedSourceFiles != null)
      {
        foreach (string sourceFile in _excludedSourceFiles)
        {
          _logger.LogVerbose($"Excluded source file: '{FileSystem.EscapeFileName(sourceFile)}'");
        }
      }

      _result.BranchesInCompiledGeneratedClass = _branchesInCompiledGeneratedClass == null ? [] : [.. _branchesInCompiledGeneratedClass];

      return _result;
    }

    // If current type or one of his parent is excluded we'll exclude it
    // If I'm out every my children and every children of my children will be out
    private bool IsTypeExcluded(TypeDefinition type)
    {
      for (TypeDefinition current = type; current != null; current = current.DeclaringType)
      {
        // Check exclude attribute and filters
        // Issue #1843: For compiler-generated state machine types, only ignore CompilerGeneratedAttribute
        // and GeneratedCodeAttribute, but still honor other user-configured exclusion attributes.
        // State machines (async, iterator, async iterator) implement specific interfaces and their coverage is important.
        if (current.CustomAttributes.Any(attr => IsExcludeAttribute(attr) &&
                (!IsCompilerGeneratedStateMachineType(current) || !IsCompilerGeneratedOrGeneratedCodeAttribute(attr))) ||
            _instrumentationHelper.IsTypeExcluded(_module, current.FullName, _parameters.ExcludeFilters))
        {
          return true;
        }
      }

      return false;
    }

    /// <summary>
    /// Determines if an attribute is <see cref="CompilerGeneratedAttribute"/> or <see cref="System.CodeDom.Compiler.GeneratedCodeAttribute"/>.
    /// These attributes are specifically ignored for state machine types (Issue #1843) while other
    /// user-configured exclusion attributes are still honored.
    /// </summary>
    private static bool IsCompilerGeneratedOrGeneratedCodeAttribute(CustomAttribute attr)
    {
      return attr.AttributeType.FullName == typeof(CompilerGeneratedAttribute).FullName ||
             attr.AttributeType.FullName == "System.CodeDom.Compiler.GeneratedCodeAttribute";
    }

    /// <summary>
    /// Determines if a type is a compiler-generated state machine by checking for known state machine interfaces.
    /// Issue #1843: Compiler-generated state machines should NOT be excluded from instrumentation
    /// even though they have [CompilerGenerated] attribute.
    /// </summary>
    /// <remarks>
    /// Checks for the following state machine interfaces:
    /// - <c>IAsyncStateMachine</c>: async method state machines
    /// - <c>IEnumerator</c>/<c>IEnumerator&lt;T&gt;</c>: iterator (yield) state machines
    /// - <c>IAsyncEnumerator&lt;T&gt;</c>: async iterator state machines
    /// </remarks>
    private static bool IsCompilerGeneratedStateMachineType(TypeDefinition type)
    {
      return type.Interfaces.Any(i =>
        i.InterfaceType.FullName == "System.Runtime.CompilerServices.IAsyncStateMachine" ||
        i.InterfaceType.FullName == "System.Collections.IEnumerator" ||
        i.InterfaceType.FullName.StartsWith("System.Collections.Generic.IEnumerator`") ||
        i.InterfaceType.FullName.StartsWith("System.Collections.Generic.IAsyncEnumerator`"));
    }

    // Instrumenting Interlocked which is used for recording hits would cause an infinite loop.
    private bool Is_System_Threading_Interlocked_CoreLib_Type(TypeDefinition type)
    {
      return _isCoreLibrary && type.FullName == "System.Threading.Interlocked";
    }

    // Have to do this before we start writing to a module, as we'll get into file
    // locking issues if we do it while writing.
    private void CreateReachabilityHelper()
    {
      using Stream stream = _fileSystem.NewFileStream(_module, FileMode.Open, FileAccess.Read);
      using var resolver = new NetstandardAwareAssemblyResolver(_module, _logger);
      resolver.AddSearchDirectory(Path.GetDirectoryName(_module));
      var parameters = new ReaderParameters { ReadSymbols = true, AssemblyResolver = resolver };
      if (_isCoreLibrary)
      {
        parameters.MetadataImporterProvider = new CoreLibMetadataImporterProvider();
      }

      using var module = ModuleDefinition.ReadModule(stream, parameters);
      _reachabilityHelper = ReachabilityHelper.CreateForModule(module, _doesNotReturnAttributes, _logger);
    }

    private void InstrumentModule()
    {
      CreateReachabilityHelper();

      using Stream stream = _fileSystem.NewFileStream(_module, FileMode.Open, FileAccess.ReadWrite);
      using var resolver = new NetstandardAwareAssemblyResolver(_module, _logger);
      resolver.AddSearchDirectory(Path.GetDirectoryName(_module));
      var parameters = new ReaderParameters { ReadSymbols = true, AssemblyResolver = resolver };
      if (_isCoreLibrary)
      {
        parameters.MetadataImporterProvider = new CoreLibMetadataImporterProvider();
      }

      using var module = ModuleDefinition.ReadModule(stream, parameters);
      foreach (CustomAttribute customAttribute in module.Assembly.CustomAttributes)
      {
        if (IsExcludeAttribute(customAttribute))
        {
          _logger.LogVerbose($"Excluded module: '{module}' for assembly level attribute {customAttribute.AttributeType.FullName}");
          SkipModule = true;
          return;
        }
      }

      bool containsAppContext = module.GetType(nameof(System), nameof(AppContext)) != null;
      IEnumerable<TypeDefinition> types = module.GetTypes();
      AddCustomModuleTrackerToModule(module);

      CustomDebugInformation sourceLinkDebugInfo = module.CustomDebugInformations.FirstOrDefault(c => c.Kind == CustomDebugInformationKind.SourceLink);
      if (sourceLinkDebugInfo != null)
      {
        _result.SourceLink = ((SourceLinkDebugInformation)sourceLinkDebugInfo).Content;
      }

      foreach (TypeDefinition type in types)
      {
        if (
            !Is_System_Threading_Interlocked_CoreLib_Type(type) &&
            !IsTypeExcluded(type) &&
            _instrumentationHelper.IsTypeIncluded(_module, type.FullName, _parameters.IncludeFilters)
            )
        {
          InstrumentType(type);
        }
      }

      // Fixup the custom tracker class constructor, according to all instrumented types
      if (_customTrackerRegisterUnloadEventsMethod == null)
      {
        _customTrackerRegisterUnloadEventsMethod = new MethodReference(
            nameof(ModuleTrackerTemplate.RegisterUnloadEvents), module.TypeSystem.Void, _customTrackerTypeDef);
      }

      Instruction lastInstr = _customTrackerClassConstructorIl.Body.Instructions[_customTrackerClassConstructorIl.Body.Instructions.Count - 1];

      _customTrackerClassConstructorIl.InsertBefore(lastInstr, Instruction.Create(OpCodes.Ldc_I4, _result.HitCandidates.Count));
      _customTrackerClassConstructorIl.InsertBefore(lastInstr, Instruction.Create(OpCodes.Newarr, module.TypeSystem.Int32));
      _customTrackerClassConstructorIl.InsertBefore(lastInstr, Instruction.Create(OpCodes.Stsfld, _customTrackerHitsArray));
      _customTrackerClassConstructorIl.InsertBefore(lastInstr, Instruction.Create(OpCodes.Ldstr, _result.HitsFilePath));
      _customTrackerClassConstructorIl.InsertBefore(lastInstr, Instruction.Create(OpCodes.Stsfld, _customTrackerHitsFilePath));
      _customTrackerClassConstructorIl.InsertBefore(lastInstr, Instruction.Create(_parameters.SingleHit ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0));
      _customTrackerClassConstructorIl.InsertBefore(lastInstr, Instruction.Create(OpCodes.Stsfld, _customTrackerSingleHit));
      _customTrackerClassConstructorIl.InsertBefore(lastInstr, Instruction.Create(OpCodes.Ldc_I4_1));
      _customTrackerClassConstructorIl.InsertBefore(lastInstr, Instruction.Create(OpCodes.Stsfld, _customTrackerFlushHitFile));

      if (!containsAppContext)
      {
        // For "normal" cases, where the instrumented assembly is not the core library, we add a call to
        // RegisterUnloadEvents to the static constructor of the generated custom tracker. Due to static
        // initialization constraints, the core library is handled separately below.
        // NOTE: this insertion must follow the field initialisations above; HitsFilePath must be set
        // before RegisterUnloadEvents runs.
        _customTrackerClassConstructorIl.InsertBefore(lastInstr, Instruction.Create(OpCodes.Call, _customTrackerRegisterUnloadEventsMethod));
      }

      if (containsAppContext)
      {
        // Handle the core library by instrumenting System.AppContext.OnProcessExit to directly call
        // the UnloadModule method of the custom tracker type. This avoids loops between the static
        // initialization of the custom tracker and the static initialization of the hosting AppDomain
        // (which for the core library case will be instrumented code).
        var eventArgsType = new TypeReference(nameof(System), nameof(EventArgs), module, module.TypeSystem.CoreLibrary);
        var customTrackerUnloadModule = new MethodReference(nameof(ModuleTrackerTemplate.UnloadModule), module.TypeSystem.Void, _customTrackerTypeDef);
        customTrackerUnloadModule.Parameters.Add(new ParameterDefinition(module.TypeSystem.Object));
        customTrackerUnloadModule.Parameters.Add(new ParameterDefinition(eventArgsType));

        var appContextType = new TypeReference(nameof(System), nameof(AppContext), module, module.TypeSystem.CoreLibrary);
        MethodDefinition onProcessExitMethod = new MethodReference("OnProcessExit", module.TypeSystem.Void, appContextType).Resolve();
        ILProcessor onProcessExitIl = onProcessExitMethod.Body.GetILProcessor();

        // Put the OnProcessExit body inside try/finally to ensure the call to the UnloadModule.
        Instruction lastInst = onProcessExitMethod.Body.Instructions.Last();
        var firstNullParam = Instruction.Create(OpCodes.Ldnull);
        var secondNullParam = Instruction.Create(OpCodes.Ldnull);
        var callUnload = Instruction.Create(OpCodes.Call, customTrackerUnloadModule);
        onProcessExitIl.InsertAfter(lastInst, firstNullParam);
        onProcessExitIl.InsertAfter(firstNullParam, secondNullParam);
        onProcessExitIl.InsertAfter(secondNullParam, callUnload);
        var endFinally = Instruction.Create(OpCodes.Endfinally);
        onProcessExitIl.InsertAfter(callUnload, endFinally);
        Instruction ret = onProcessExitIl.Create(OpCodes.Ret);
        Instruction leaveAfterFinally = onProcessExitIl.Create(OpCodes.Leave, ret);
        onProcessExitIl.InsertAfter(endFinally, ret);
        foreach (Instruction inst in onProcessExitMethod.Body.Instructions.ToArray())
        {
          // Patch ret to leave after the finally
          if (inst.OpCode == OpCodes.Ret && inst != ret)
          {
            Instruction leaveBodyInstAfterFinally = onProcessExitIl.Create(OpCodes.Leave, ret);
            Instruction prevInst = inst.Previous;
            onProcessExitMethod.Body.Instructions.Remove(inst);
            onProcessExitIl.InsertAfter(prevInst, leaveBodyInstAfterFinally);
          }
        }
        var handler = new ExceptionHandler(ExceptionHandlerType.Finally)
        {
          TryStart = onProcessExitIl.Body.Instructions[0],
          TryEnd = firstNullParam,
          HandlerStart = firstNullParam,
          HandlerEnd = ret
        };

        onProcessExitMethod.Body.ExceptionHandlers.Add(handler);
      }

      module.Write(stream, new WriterParameters { WriteSymbols = true });
    }

    private void AddCustomModuleTrackerToModule(ModuleDefinition module)
    {
      using Stream trackerTemplateStream = GetTrackerTemplateAssemblyStream();
      using (var coverletInstrumentationAssembly = AssemblyDefinition.ReadAssembly(trackerTemplateStream))
      {
        TypeDefinition moduleTrackerTemplate = coverletInstrumentationAssembly.MainModule.GetType(
            "Coverlet.Core.Instrumentation", nameof(ModuleTrackerTemplate));

        _customTrackerTypeDef = new TypeDefinition(
            "Coverlet.Core.Instrumentation.Tracker", Path.GetFileNameWithoutExtension(module.Name) + "_" + _identifier, moduleTrackerTemplate.Attributes)
        {
          BaseType = module.TypeSystem.Object
        };
        foreach (FieldDefinition fieldDef in moduleTrackerTemplate.Fields)
        {
          var fieldClone = new FieldDefinition(fieldDef.Name, fieldDef.Attributes, fieldDef.FieldType)
          {
            FieldType = ImportToCoreLibrary(module, fieldDef.FieldType)
          };

          _customTrackerTypeDef.Fields.Add(fieldClone);

          if (fieldClone.Name == nameof(ModuleTrackerTemplate.HitsArray))
            _customTrackerHitsArray = fieldClone;
          else if (fieldClone.Name == nameof(ModuleTrackerTemplate.HitsFilePath))
            _customTrackerHitsFilePath = fieldClone;
          else if (fieldClone.Name == nameof(ModuleTrackerTemplate.SingleHit))
            _customTrackerSingleHit = fieldClone;
          else if (fieldClone.Name == nameof(ModuleTrackerTemplate.FlushHitFile))
            _customTrackerFlushHitFile = fieldClone;
        }

        foreach (MethodDefinition methodDef in moduleTrackerTemplate.Methods)
        {
          var methodOnCustomType = new MethodDefinition(methodDef.Name, methodDef.Attributes, ImportToCoreLibrary(module, methodDef.ReturnType));

          foreach (ParameterDefinition parameter in methodDef.Parameters)
          {
            methodOnCustomType.Parameters.Add(new ParameterDefinition(ImportToCoreLibrary(module, parameter.ParameterType)));
          }

          foreach (VariableDefinition variable in methodDef.Body.Variables)
          {
            methodOnCustomType.Body.Variables.Add(new VariableDefinition(ImportToCoreLibrary(module, variable.VariableType)));
          }

          methodOnCustomType.Body.InitLocals = methodDef.Body.InitLocals;

          ILProcessor ilProcessor = methodOnCustomType.Body.GetILProcessor();
          if (methodDef.Name == ".cctor")
            _customTrackerClassConstructorIl = ilProcessor;

          foreach (Instruction instr in methodDef.Body.Instructions)
          {
            if (instr.Operand is MethodReference methodReference)
            {
              if (!methodReference.FullName.Contains(moduleTrackerTemplate.Namespace))
              {
                // External method references, just import then
                instr.Operand = ImportMethodToCoreLibrary(module, methodReference);
              }
              else
              {
                // Move to the custom type
                var updatedMethodReference = new MethodReference(methodReference.Name, ImportToCoreLibrary(module, methodReference.ReturnType), _customTrackerTypeDef);
                foreach (ParameterDefinition parameter in methodReference.Parameters)
                  updatedMethodReference.Parameters.Add(new ParameterDefinition(parameter.Name, parameter.Attributes, ImportToCoreLibrary(module, parameter.ParameterType)));

                instr.Operand = updatedMethodReference;
              }
            }
            else if (instr.Operand is FieldReference fieldReference)
            {
              instr.Operand = _customTrackerTypeDef.Fields.Single(fd => fd.Name == fieldReference.Name);
            }
            else if (instr.Operand is TypeReference typeReference)
            {
              instr.Operand = ImportToCoreLibrary(module, typeReference);
            }

            ilProcessor.Append(instr);
          }

          foreach (ExceptionHandler handler in methodDef.Body.ExceptionHandlers)
          {
            if (handler.CatchType != null)
            {
              handler.CatchType = ImportToCoreLibrary(module, handler.CatchType);
            }

            methodOnCustomType.Body.ExceptionHandlers.Add(handler);
          }

          _customTrackerTypeDef.Methods.Add(methodOnCustomType);
        }

        foreach (CustomAttribute templateAttribute in moduleTrackerTemplate.CustomAttributes)
        {
          var attributeClone = new CustomAttribute(module.ImportReference(templateAttribute.Constructor));
          foreach (CustomAttributeArgument arg in templateAttribute.ConstructorArguments)
            attributeClone.ConstructorArguments.Add(new CustomAttributeArgument(module.ImportReference(arg.Type), arg.Value));

          _customTrackerTypeDef.CustomAttributes.Add(attributeClone);
        }

        module.Types.Add(_customTrackerTypeDef);
      }

      Debug.Assert(_customTrackerHitsArray != null);
      Debug.Assert(_customTrackerClassConstructorIl != null);
    }

    /// <summary>
    /// Returns a stream over the netstandard2.0-compiled <see cref="ModuleTrackerTemplate"/> assembly
    /// that is embedded in coverlet.core. The tracker IL injected into instrumented modules is copied
    /// from this assembly rather than from the running coverlet.core build, so that a net8.0+ build of
    /// coverlet.core never injects IL referencing net6+ only BCL types (e.g.
    /// DefaultInterpolatedStringHandler) that cannot be JIT-compiled on .NET Framework.
    /// </summary>
    private static Stream GetTrackerTemplateAssemblyStream()
    {
      const string trackerTemplateResourceName = "coverlet.template.dll";

      System.Reflection.Assembly coreAssembly = typeof(Instrumenter).Assembly;
      string resourceName = Array.Find(
          coreAssembly.GetManifestResourceNames(),
          name => name.EndsWith(trackerTemplateResourceName, StringComparison.OrdinalIgnoreCase));

      if (resourceName is null)
      {
        throw new InvalidOperationException(
            $"Embedded tracker template '{trackerTemplateResourceName}' was not found in '{coreAssembly.FullName}'. " +
            "This assembly is required to inject .NET Framework-safe coverage tracking code.");
      }

      using Stream resourceStream = coreAssembly.GetManifestResourceStream(resourceName);
      if (resourceStream is null)
      {
        throw new InvalidOperationException(
            $"Embedded tracker template stream '{resourceName}' was not found in '{coreAssembly.FullName}'. " +
            "This assembly is required to inject .NET Framework-safe coverage tracking code.");
      }
      // Cecil needs a seekable stream that stays readable for the duration of the copy; use memory.
      var templateStream = new MemoryStream();
      resourceStream.CopyTo(templateStream);
      templateStream.Position = 0;
      return templateStream;
    }

    /// <summary>
    /// Determines if the target module uses mscorlib as its core library (i.e., targets .NET Framework).
    /// For .NET Framework, CoreLibrary.Name is "mscorlib".
    /// For .NET Core/.NET 5+, CoreLibrary.Name is typically "System.Runtime" or "System.Private.CoreLib".
    /// </summary>
    private static bool IsNetFrameworkTarget(ModuleDefinition module)
    {
      return module.TypeSystem.CoreLibrary.Name == "mscorlib";
    }

    /// <summary>
    /// Imports a type reference. For .NET Framework targets, redirects the scope to mscorlib.
    /// This is necessary because the coverlet assembly (built for .NET 8) references types through
    /// System.Runtime, but .NET Framework doesn't have System.Runtime - these types are in mscorlib.
    /// For .NET Core targets, the original scope is preserved (the original behavior worked correctly).
    /// </summary>
    private static TypeReference ImportToCoreLibrary(ModuleDefinition module, TypeReference type)
    {
      TypeReference importedRef = module.ImportReference(type);

      // Only redirect scope for .NET Framework targets where System.Runtime doesn't exist
      if (IsNetFrameworkTarget(module))
      {
        importedRef.GetElementType().Scope = module.TypeSystem.CoreLibrary;
      }

      return importedRef;
    }

    /// <summary>
    /// Imports a method reference. For .NET Framework targets, redirects all type scopes to mscorlib.
    /// See ImportToCoreLibrary for rationale.
    /// </summary>
    private static MethodReference ImportMethodToCoreLibrary(ModuleDefinition module, MethodReference method)
    {
      MethodReference importedRef = module.ImportReference(method);

      // Only redirect scopes for .NET Framework targets where System.Runtime doesn't exist
      if (IsNetFrameworkTarget(module))
      {
        importedRef.DeclaringType.GetElementType().Scope = module.TypeSystem.CoreLibrary;

        foreach (ParameterDefinition parameter in importedRef.Parameters)
        {
          if (parameter.ParameterType.Scope == module.TypeSystem.CoreLibrary)
          {
            continue;
          }

          parameter.ParameterType.GetElementType().Scope = module.TypeSystem.CoreLibrary;
        }

        if (importedRef.ReturnType.Scope != module.TypeSystem.CoreLibrary)
        {
          importedRef.ReturnType.GetElementType().Scope = module.TypeSystem.CoreLibrary;
        }
      }

      return importedRef;
    }

    private bool IsMethodOfCompilerGeneratedClassOfAsyncStateMachineToBeExcluded(MethodDefinition method)
    {
      // Type compiler generated, the async state machine
      TypeDefinition typeDefinition = method.DeclaringType;
      if (typeDefinition.DeclaringType is null)
      {
        return false;
      }

      // Search in type that contains async state machine, compiler generates async state machine in private nested class
      foreach (MethodDefinition typeMethod in typeDefinition.DeclaringType.Methods)
      {
        // If we find the async state machine attribute on method
        CustomAttribute attribute;
        if ((attribute = typeMethod.CustomAttributes.SingleOrDefault(a => a.AttributeType.FullName == typeof(AsyncStateMachineAttribute).FullName)) != null)
        {
          // If the async state machine generated by compiler is "associated" to this method we check for exclusions
          // The associated type is specified on attribute constructor
          // https://docs.microsoft.com/en-us/dotnet/api/system.runtime.compilerservices.asyncstatemachineattribute.-ctor?view=netcore-3.1
          if (attribute.ConstructorArguments[0].Value == method.DeclaringType && typeMethod.CustomAttributes.Any(IsExcludeAttribute))
          {
            return true;
          }
        }
      }
      return false;
    }

    private void InstrumentType(TypeDefinition type)
    {
      IEnumerable<MethodDefinition> methods = type.GetMethods();

      foreach (MethodDefinition method in methods)
      {
        MethodDefinition actualMethod = method;
        IEnumerable<CustomAttribute> customAttributes = method.CustomAttributes;
        bool isLocalFunction = _instrumentationHelper.IsLocalMethod(method.Name);
        if (isLocalFunction)
          actualMethod = methods.FirstOrDefault(m => m.Name == method.Name.Split('>')[0].Substring(1)) ?? method;

        if (actualMethod.IsGetter || actualMethod.IsSetter)
        {
          if (_parameters.SkipAutoProps && IsCompilerGenerated(actualMethod))
          {
            continue;
          }

          PropertyDefinition prop = type.Properties.FirstOrDefault(p => p.GetMethod?.FullName.Equals(actualMethod.FullName) == true ||
                                                                          p.SetMethod?.FullName.Equals(actualMethod.FullName) == true);
          if (prop?.HasCustomAttributes == true)
            customAttributes = customAttributes.Union(prop.CustomAttributes);
        }

        if (IsMethodOfCompilerGeneratedClassOfAsyncStateMachineToBeExcluded(method))
        {
          continue;
        }

        if (_excludedLambdaMethods != null && _excludedLambdaMethods.Contains(method.FullName))
        {
          continue;
        }

        // Issue #2045: Local functions are compiled as regular methods decorated with
        // [CompilerGeneratedAttribute] by Roslyn. Since this attribute is in the default
        // ExcludeByAttribute list, local functions would otherwise be entirely excluded
        // from instrumentation. Mirror the Issue #1843 state-machine carve-out: ignore
        // CompilerGenerated/GeneratedCode attributes for local functions, but still honor
        // other user-configured exclusion attributes (e.g. ExcludeFromCodeCoverage).
        bool isExcluded = isLocalFunction
            ? customAttributes.Any(attr => IsExcludeAttribute(attr) && !IsCompilerGeneratedOrGeneratedCodeAttribute(attr))
            : customAttributes.Any(IsExcludeAttribute);

        if (!isExcluded)
        {
          InstrumentMethod(method);
        }
        else
        {
          (_excludedLambdaMethods ??= []).AddRange(CollectLambdaMethodsInsideLocalFunction(method));
          _excludedMethodSections ??= [];
          AnalyzeCompileGeneratedTypesForExcludedMethod(method);
          CacheExcludedMethodSection(method);
        }
      }

      IEnumerable<MethodDefinition> ctors = type.GetConstructors();
      foreach (MethodDefinition ctor in ctors)
      {
        if (!ctor.CustomAttributes.Any(IsExcludeAttribute) && !IsCompilerGenerated(ctor))
        {
          InstrumentMethod(ctor);
        }
      }
    }

    private static bool IsCompilerGenerated(IMemberDefinition member)
    {
      return member.CustomAttributes.Any(ca => ca.AttributeType.FullName == typeof(CompilerGeneratedAttribute).FullName);
    }

    private void InstrumentMethod(MethodDefinition method)
    {
      string sourceFile = method.DebugInformation.SequencePoints.Select(s => _sourceRootTranslator.ResolveFilePath(s.Document.Url)).FirstOrDefault();

      if (string.IsNullOrEmpty(sourceFile)) return;

      // A method can have sequence points in several documents, for example a constructor that combines the field initializers of
      // every part of a partial class. It is only skipped entirely when all of its visible sequence points are in excluded files.
      // Sequence points in excluded files of a method that is instrumented are skipped in InstrumentIL.
      if (_parameters.ExcludedSourceFiles is { Length: > 0 } && IsExcludedMethod(method))
      {
        return;
      }

      MethodBody methodBody = GetMethodBody(method);
      if (methodBody == null)
        return;

      if (method.IsNative)
        return;

      InstrumentIL(method);
    }

    private bool IsExcludedMethod(MethodDefinition method)
    {
      bool hasVisibleSequencePoint = false;
      foreach (SequencePoint sequencePoint in method.DebugInformation.SequencePoints)
      {
        if (sequencePoint.IsHidden)
        {
          continue;
        }

        hasVisibleSequencePoint = true;
        if (!IsDocumentExcluded(sequencePoint.Document.Url))
        {
          return false;
        }
      }

      // A method without visible sequence points is excluded by its first (hidden) sequence point, as it always was.
      return hasVisibleSequencePoint || IsDocumentExcluded(method.DebugInformation.SequencePoints[0].Document.Url);
    }
    /// <summary>
    /// Determines whether the source file of a document matches the exclude-by-file rules. Excluded files are remembered
    /// so they can be logged once instrumentation of the module completes.
    /// </summary>
    private bool IsDocumentExcluded(string documentUrl)
    {
      if (_parameters.ExcludedSourceFiles is not { Length: > 0 } || string.IsNullOrEmpty(documentUrl))
      {
        return false;
      }

      if (_excludedDocumentCache.TryGetValue(documentUrl, out bool isExcluded))
      {
        return isExcluded;
      }

      string sourceFile = _sourceRootTranslator.ResolveFilePath(documentUrl);
      isExcluded = !string.IsNullOrEmpty(sourceFile) && _excludedFilesHelper.Exclude(sourceFile);

      if (isExcluded && !(_excludedSourceFiles ??= []).Contains(sourceFile))
      {
        _excludedSourceFiles.Add(sourceFile);
      }

      _excludedDocumentCache[documentUrl] = isExcluded;
      return isExcluded;
    }

    /// <summary>
    /// The base idea is to inject an int placeholder for every sequence point. We register source+placeholder+lines(from sequence point) for final accounting.
    /// Instrumentation alg(current instruction: instruction we're analyzing):
    /// 1) We get all branches for the method
    /// 2) We get the sequence point of every instruction of method(start line/end line)
    /// 3) We check if current instruction is reachable and coverable
    /// 4) For every sequence point of an instruction we put load(int hint placeholder)+call opcode above current instruction
    /// 5) Place branch counters on the originating edges and redirect each branch to its own counter
    /// 6) Patch jumps and exception boundaries to the first line counter at each target
    /// </summary>
    private void InstrumentIL(MethodDefinition method)
    {
      method.Body.SimplifyMacros();
      ILProcessor processor = method.Body.GetILProcessor();
      int count = processor.Body.Instructions.Count;
      IReadOnlyList<BranchPoint> branchPoints = _cecilSymbolHelper.GetBranchPoints(method);
      IDictionary<int, Instruction> targetsMap = new Dictionary<int, Instruction>();
      // Switch arms sharing a destination still have separate branch counters.
      IDictionary<(int branchOffset, int path), Instruction> branchRedirectMap = new Dictionary<(int, int), Instruction>();
      var coverableOffsets = new HashSet<int>();

      // Inserted instructions have stale offsets, so only rewrite original branch operands.
      List<Instruction> originalInstructions = [.. processor.Body.Instructions];
      Dictionary<int, Instruction> originalByOffset = originalInstructions.ToDictionary(instruction => instruction.Offset);

      System.Collections.Immutable.ImmutableArray<ReachabilityHelper.UnreachableRange> unreachableRanges = _reachabilityHelper.FindUnreachableIL(processor.Body.Instructions, processor.Body.ExceptionHandlers);
      int currentUnreachableRangeIx = 0;
      for (int n = 0; n < count; n++)
      {
        Instruction currentInstruction = originalInstructions[n];
        SequencePoint sequencePoint = method.DebugInformation.GetSequencePoint(currentInstruction);

        // make sure we're looking at the correct unreachable range (if any)
        int instrOffset = currentInstruction.Offset;
        while (currentUnreachableRangeIx < unreachableRanges.Length && instrOffset > unreachableRanges[currentUnreachableRangeIx].EndOffset)
        {
          currentUnreachableRangeIx++;
        }

        // determine if the unreachable
        bool isUnreachable = false;
        if (currentUnreachableRangeIx < unreachableRanges.Length)
        {
          ReachabilityHelper.UnreachableRange range = unreachableRanges[currentUnreachableRangeIx];
          isUnreachable = instrOffset >= range.StartOffset && instrOffset <= range.EndOffset;
        }

        // Check is both reachable, _and_ coverable
        if (isUnreachable || _cecilSymbolHelper.SkipNotCoverableInstruction(method, currentInstruction))
        {
          continue;
        }

        if (sequencePoint != null && !sequencePoint.IsHidden)
        {
          if (_cecilSymbolHelper.SkipInlineAssignedAutoProperty(_parameters.SkipAutoProps, method,
                currentInstruction) || IsInsideExcludedMethodSection(sequencePoint))
          {
            continue;
          }

          if (IsDocumentExcluded(sequencePoint.Document.Url))
          {
            // No line probe for an excluded file, but the instruction stays a valid branch destination: a branch that
            // belongs to a regular file may jump to code that lives in an excluded file (for example through #line).
            coverableOffsets.Add(currentInstruction.Offset);
            continue;
          }

          Instruction firstInjectedInstrumentedOpCode = AddInstrumentationCode(method, processor, currentInstruction, sequencePoint);
          targetsMap.Add(currentInstruction.Offset, firstInjectedInstrumentedOpCode);
        }

        coverableOffsets.Add(currentInstruction.Offset);
      }

      // Keep edge blocks in the branch's exception region and use forward jumps so branches
      // with values left on the stack remain valid. The default block falls through naturally.
      foreach (IGrouping<int, BranchPoint> group in branchPoints
          .Where(point => point.StartLine != -1 && point.Document is not null && coverableOffsets.Contains(point.EndOffset) && !IsDocumentExcluded(point.Document))
          .GroupBy(point => point.Offset))
      {
        Instruction branch = originalByOffset[group.Key];
        Instruction defaultLabel = Instruction.Create(OpCodes.Nop);
        processor.InsertAfter(branch, defaultLabel);
        Instruction defaultAnchor = defaultLabel;
        BranchPoint defaultPath = group.FirstOrDefault(point => point.Path == 0);
        if (defaultPath is not null)
        {
          AddEdgeCounter(method, processor, defaultPath, ref defaultAnchor);
        }

        Instruction anchor = branch;
        foreach (BranchPoint point in group.Where(point => point.Path != 0))
        {
          Instruction destination = branch.Operand is Instruction single ? single : ((Instruction[])branch.Operand)[point.Path - 1];
          Instruction counter = AddEdgeCounter(method, processor, point, ref anchor);
          branchRedirectMap.Add((point.Offset, point.Path), counter);
          Instruction jump = Instruction.Create(OpCodes.Br, targetsMap.TryGetValue(destination.Offset, out Instruction entry) ? entry : destination);
          processor.InsertAfter(anchor, jump);
          anchor = jump;
        }

        Instruction skip = Instruction.Create(OpCodes.Br, defaultLabel);
        processor.InsertAfter(branch, skip);
      }

      foreach (Instruction bodyInstruction in originalInstructions)
        ReplaceInstructionTarget(bodyInstruction, targetsMap, branchRedirectMap);

      foreach (ExceptionHandler handler in processor.Body.ExceptionHandlers)
        ReplaceExceptionHandlerBoundary(handler, targetsMap);

      method.Body.OptimizeMacros();
    }

    private Instruction AddInstrumentationCode(MethodDefinition method, ILProcessor processor, Instruction instruction, SequencePoint sequencePoint)
    {
      if (!_result.Documents.TryGetValue(_sourceRootTranslator.ResolveFilePath(sequencePoint.Document.Url), out Document document))
      {
        document = new Document
        {
          Path = _sourceRootTranslator.ResolveFilePath(sequencePoint.Document.Url),
          Index = _result.Documents.Count
        };
        _result.Documents.Add(document.Path, document);
      }

      for (int i = sequencePoint.StartLine; i <= sequencePoint.EndLine; i++)
      {
        if (!document.Lines.ContainsKey(i))
          document.Lines.Add(i, new Line { Number = i, Class = method.DeclaringType.FullName, Method = method.FullName });
      }

      _result.HitCandidates.Add(new HitCandidate(false, document.Index, sequencePoint.StartLine, sequencePoint.EndLine));

      return AddInstrumentationInstructions(method, processor, instruction, _result.HitCandidates.Count - 1);
    }

    private void EnsureCustomTrackerRecordHitMethod(MethodDefinition method)
    {
      if (_customTrackerRecordHitMethod is not null)
        return;

      string recordHitMethodName;
      if (_parameters.SingleHit)
      {
        recordHitMethodName = _isCoreLibrary
            ? nameof(ModuleTrackerTemplate.RecordSingleHitInCoreLibrary)
            : nameof(ModuleTrackerTemplate.RecordSingleHit);
      }
      else
      {
        recordHitMethodName = _isCoreLibrary
            ? nameof(ModuleTrackerTemplate.RecordHitInCoreLibrary)
            : nameof(ModuleTrackerTemplate.RecordHit);
      }

      _customTrackerRecordHitMethod = new MethodReference(
          recordHitMethodName, method.Module.TypeSystem.Void, _customTrackerTypeDef);
      _customTrackerRecordHitMethod.Parameters.Add(new ParameterDefinition("hitLocationIndex", ParameterAttributes.None, method.Module.TypeSystem.Int32));
    }

    private Instruction AddEdgeCounter(MethodDefinition method, ILProcessor processor, BranchPoint branchPoint, ref Instruction anchor)
    {
      RegisterBranchHitCandidate(method, branchPoint, out Document document);
      _result.HitCandidates.Add(new HitCandidate(true, document.Index, branchPoint.StartLine, (int)branchPoint.Ordinal));
      EnsureCustomTrackerRecordHitMethod(method);

      Instruction index = Instruction.Create(OpCodes.Ldc_I4, _result.HitCandidates.Count - 1);
      Instruction call = Instruction.Create(OpCodes.Call, _customTrackerRecordHitMethod);
      processor.InsertAfter(anchor, index);
      processor.InsertAfter(index, call);
      anchor = call;
      return index;
    }

    private void RegisterBranchHitCandidate(MethodDefinition method, BranchPoint branchPoint, out Document document)
    {
      if (!_result.Documents.TryGetValue(_sourceRootTranslator.ResolveFilePath(branchPoint.Document), out document))
      {
        document = new Document
        {
          Path = _sourceRootTranslator.ResolveFilePath(branchPoint.Document),
          Index = _result.Documents.Count
        };
        _result.Documents.Add(document.Path, document);
      }

      var key = new BranchKey(branchPoint.StartLine, (int)branchPoint.Ordinal);
      if (!document.Branches.ContainsKey(key))
      {
        document.Branches.Add(
            key,
            new Branch
            {
              Number = branchPoint.StartLine,
              Class = method.DeclaringType.FullName,
              Method = method.FullName,
              Offset = branchPoint.Offset,
              EndOffset = branchPoint.EndOffset,
              Path = branchPoint.Path,
              Ordinal = branchPoint.Ordinal,
              IsReachable = branchPoint.IsReachable
            }
        );

        if (IsCompilerGenerated(method.DeclaringType))
        {
          if (_branchesInCompiledGeneratedClass == null)
          {
            _branchesInCompiledGeneratedClass = [];
          }

          if (!_branchesInCompiledGeneratedClass.Contains(method.FullName))
          {
            _branchesInCompiledGeneratedClass.Add(method.FullName);
          }
        }
      }
    }

    private Instruction AddInstrumentationInstructions(MethodDefinition method, ILProcessor processor, Instruction instruction, int hitEntryIndex)
    {
      EnsureCustomTrackerRecordHitMethod(method);

      var indxInstr = Instruction.Create(OpCodes.Ldc_I4, hitEntryIndex);
      var callInstr = Instruction.Create(OpCodes.Call, _customTrackerRecordHitMethod);

      processor.InsertBefore(instruction, callInstr);
      processor.InsertBefore(callInstr, indxInstr);

      return indxInstr;
    }

    private static void ReplaceInstructionTarget(Instruction instruction, IDictionary<int, Instruction> targetsMap,
        IDictionary<(int branchOffset, int path), Instruction> branchRedirectMap)
    {
      if (instruction.Operand is Instruction operandInstruction)
      {
        // Simple conditional branch: the only taken-path trampoline always has path = 1.
        if (branchRedirectMap.TryGetValue((instruction.Offset, 1), out Instruction trampolineStart))
        {
          instruction.Operand = trampolineStart;
        }
        else if (targetsMap.TryGetValue(operandInstruction.Offset, out Instruction newTarget))
        {
          instruction.Operand = newTarget;
        }
      }
      else if (instruction.Operand is Instruction[] operandInstructions)
      {
        for (int i = 0; i < operandInstructions.Length; i++)
        {
          // Switch arm at index i has path i+1 (path 0 is the fall-through / default).
          if (branchRedirectMap.TryGetValue((instruction.Offset, i + 1), out Instruction trampolineStart))
            operandInstructions[i] = trampolineStart;
          else if (targetsMap.TryGetValue(operandInstructions[i].Offset, out Instruction newTarget))
            operandInstructions[i] = newTarget;
        }
      }
    }

    private static void ReplaceExceptionHandlerBoundary(ExceptionHandler handler, IDictionary<int, Instruction> targetsMap)
    {
      if (handler.FilterStart is not null && targetsMap.TryGetValue(handler.FilterStart.Offset, out Instruction newFilterStart))
        handler.FilterStart = newFilterStart;

      if (handler.HandlerEnd is not null && targetsMap.TryGetValue(handler.HandlerEnd.Offset, out Instruction newHandlerEnd))
        handler.HandlerEnd = newHandlerEnd;

      if (handler.HandlerStart is not null && targetsMap.TryGetValue(handler.HandlerStart.Offset, out Instruction newHandlerStart))
        handler.HandlerStart = newHandlerStart;

      if (handler.TryEnd is not null && targetsMap.TryGetValue(handler.TryEnd.Offset, out Instruction newTryEnd))
        handler.TryEnd = newTryEnd;

      // Keep exception boundaries coordinated with branch-target rewriting.
      // When a counter is inserted before TryStart and branch targets are rewritten to that
      // counter, TryStart must move as well so intra-try back-edges remain inside the protected
      // region (for example release-optimized do/while loops inside try/finally).
      if (handler.TryStart is not null && targetsMap.TryGetValue(handler.TryStart.Offset, out Instruction newTryStart))
        handler.TryStart = newTryStart;
    }

    private bool IsExcludeAttribute(CustomAttribute customAttribute)
    {
      return Array.IndexOf(_excludedAttributes, customAttribute.AttributeType.Name) != -1 ||
             Array.IndexOf(_excludedAttributes, customAttribute.AttributeType.FullName) != -1;
    }

    private static MethodBody GetMethodBody(MethodDefinition method)
    {
      try
      {
        return method.HasBody ? method.Body : null;
      }
      catch
      {
        return null;
      }
    }

    private bool IsInsideExcludedMethodSection(SequencePoint sequencePoint)
    {
      if (_excludedMethodSections is null) return false;

      bool IsInsideExcludedSection(SequencePoint firstSequencePoint, SequencePoint lastSequencePoint)
      {
        bool isInsideSameSourceFile = sequencePoint.Document.Url.Equals(firstSequencePoint.Document.Url);
        bool isInsideExcludedMethod = sequencePoint.StartLine >= Math.Min(firstSequencePoint.StartLine, firstSequencePoint.EndLine) &&
                                      sequencePoint.StartLine <= Math.Max(lastSequencePoint.StartLine, lastSequencePoint.EndLine);
        return isInsideExcludedMethod && isInsideSameSourceFile;
      }

      return _excludedMethodSections
        .Where(x => x is { firstSequencePoint: not null, lastSequencePoint: not null })
        .Any(x => IsInsideExcludedSection(x.firstSequencePoint, x.lastSequencePoint));
    }

    private void AnalyzeCompileGeneratedTypesForExcludedMethod(MethodDefinition method)
    {
      IEnumerable<TypeDefinition> referencedTypes = method.CustomAttributes.Where(x => x.HasConstructorArguments)
        .SelectMany(x => x.ConstructorArguments.Select(y => y.Value as TypeDefinition));

      referencedTypes.ToList().ForEach(x =>
        x?.Methods.Where(y => y.FullName.Contains("MoveNext")).ToList().ForEach(CacheExcludedMethodSection)
      );
    }

    private void CacheExcludedMethodSection(MethodDefinition method)
    {
      _excludedMethodSections.Add((
        method.DebugInformation.SequencePoints.FirstOrDefault(x => !x.IsHidden),
        method.DebugInformation.SequencePoints.LastOrDefault(x => !x.IsHidden)));
    }

    private static IEnumerable<string> CollectLambdaMethodsInsideLocalFunction(MethodDefinition methodDefinition)
    {
      if (!methodDefinition.Name.Contains(">g__")) yield break;

      // Fix issue #1762: Methods using LibraryImport/DllImport have no body.
      // Use HasBody check as accessing Body can throw for some method types.
      if (!methodDefinition.HasBody) yield break;

      MethodBody body = GetMethodBody(methodDefinition);

      if (body is null) yield break;

      foreach (Instruction instruction in body.Instructions.ToList())
      {
        // Use null-conditional operator for mr.Name as some MethodReferences may have null names
        if (instruction.OpCode == OpCodes.Ldftn && instruction.Operand is MethodReference mr &&
            mr.Name?.Contains(">b__") == true)
        {
          yield return mr.FullName;
        }
      }
    }

    /// <summary>
    /// A custom importer created specifically to allow the instrumentation of System.Private.CoreLib by
    /// removing the external references to netstandard that are generated when instrumenting a typical
    /// assembly.
    /// </summary>
    private class CoreLibMetadataImporterProvider : IMetadataImporterProvider
    {
      public IMetadataImporter GetMetadataImporter(ModuleDefinition module)
      {
        return new CoreLibMetadataImporter(module);
      }

      private class CoreLibMetadataImporter : IMetadataImporter
      {
        private readonly ModuleDefinition _module;
        private readonly DefaultMetadataImporter _defaultMetadataImporter;

        public CoreLibMetadataImporter(ModuleDefinition module)
        {
          _module = module;
          _defaultMetadataImporter = new DefaultMetadataImporter(module);
        }

        public AssemblyNameReference ImportReference(AssemblyNameReference reference)
        {
          return _defaultMetadataImporter.ImportReference(reference);
        }

        public TypeReference ImportReference(TypeReference type, IGenericParameterProvider context)
        {
          TypeReference importedRef = _defaultMetadataImporter.ImportReference(type, context);
          importedRef.GetElementType().Scope = _module.TypeSystem.CoreLibrary;
          return importedRef;
        }

        public FieldReference ImportReference(FieldReference field, IGenericParameterProvider context)
        {
          FieldReference importedRef = _defaultMetadataImporter.ImportReference(field, context);
          importedRef.FieldType.GetElementType().Scope = _module.TypeSystem.CoreLibrary;
          return importedRef;
        }

        public MethodReference ImportReference(MethodReference method, IGenericParameterProvider context)
        {
          MethodReference importedRef = _defaultMetadataImporter.ImportReference(method, context);
          importedRef.DeclaringType.GetElementType().Scope = _module.TypeSystem.CoreLibrary;

          foreach (ParameterDefinition parameter in importedRef.Parameters)
          {
            if (parameter.ParameterType.Scope == _module.TypeSystem.CoreLibrary)
            {
              continue;
            }

            parameter.ParameterType.GetElementType().Scope = _module.TypeSystem.CoreLibrary;
          }

          if (importedRef.ReturnType.Scope != _module.TypeSystem.CoreLibrary)
          {
            importedRef.ReturnType.GetElementType().Scope = _module.TypeSystem.CoreLibrary;
          }

          return importedRef;
        }
      }
    }
  }

  // Exclude files helper https://docs.microsoft.com/en-us/dotnet/api/microsoft.extensions.filesystemglobbing.matcher?view=aspnetcore-2.2
  internal class ExcludedFilesHelper
  {
    readonly Matcher _matcher;

    public ExcludedFilesHelper(string[] excludes, ILogger logger)
    {
      if (excludes != null && excludes.Length > 0)
      {
        _matcher = new Matcher();
        foreach (string excludeRule in excludes)
        {
          if (excludeRule is null)
          {
            continue;
          }
          _matcher.AddInclude(Path.IsPathRooted(excludeRule) ? excludeRule.Substring(Path.GetPathRoot(excludeRule).Length) : excludeRule);
        }
      }
    }

    public bool Exclude(string sourceFile)
    {
      if (_matcher is null || sourceFile is null)
        return false;

      // We strip out drive because it doesn't work with globbing
      return _matcher.Match(Path.IsPathRooted(sourceFile) ? sourceFile.Substring(Path.GetPathRoot(sourceFile).Length) : sourceFile).HasMatches;
    }
  }
}
