// Minimal importer and processor contexts, so MonoGame's importers and processors run in
// code without a PipelineManager, an XNB writer or a GraphicsDevice.

using System;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework.Content.Pipeline;

namespace Mgrt.Pipeline
{
    internal sealed class Logger : ContentBuildLogger
    {
        public int Warnings;
        public override void LogMessage(string message, params object[] args) { }
        public override void LogImportantMessage(string message, params object[] args) => Console.WriteLine("xnapipe: " + Format(message, args));
        public override void LogWarning(string helpLink, ContentIdentity contentIdentity, string message, params object[] messageArgs)
        {
            Warnings++;
            Console.WriteLine("xnapipe: warning: " + (contentIdentity?.SourceFilename != null ? contentIdentity.SourceFilename + ": " : "") + Format(message, messageArgs));
        }
        private static string Format(string message, object[] args) => args == null || args.Length == 0 ? message : string.Format(message, args);
    }

    internal sealed class ImporterContext : ContentImporterContext
    {
        private readonly ContentBuildLogger logger;
        private readonly string tempDir;
        public ImporterContext(ContentBuildLogger logger, string tempDir) { this.logger = logger; this.tempDir = tempDir; }
        public override string IntermediateDirectory => tempDir;
        public override ContentBuildLogger Logger => logger;
        public override string OutputDirectory => tempDir;
        public override void AddDependency(string filename) { }
    }

    internal sealed class ProcessorContext : ContentProcessorContext
    {
        private readonly ContentBuildLogger logger;
        private readonly string tempDir;
        private readonly string source;
        private readonly OpaqueDataDictionary parameters;

        public ProcessorContext(ContentBuildLogger logger, string tempDir, string source, OpaqueDataDictionary parameters)
        {
            this.logger = logger; this.tempDir = tempDir; this.source = source; this.parameters = parameters;
        }

        public override string BuildConfiguration => "";
        public override string IntermediateDirectory => tempDir;
        public override ContentBuildLogger Logger => logger;
        public override ContentIdentity SourceIdentity => new ContentIdentity(source);
        public override string OutputDirectory => tempDir;
        public override string OutputFilename => Path.Combine(tempDir, Path.GetFileNameWithoutExtension(source) + ".xnb");
        public override OpaqueDataDictionary Parameters => parameters;
        public override Microsoft.Xna.Framework.Graphics.GraphicsProfile TargetProfile => Microsoft.Xna.Framework.Graphics.GraphicsProfile.Reach;
        public override TargetPlatform TargetPlatform => TargetPlatform.DesktopGL;
        public override void AddDependency(string filename) { }
        public override void AddOutputFile(string filename) { }

        // Textures of model materials (MaterialProcessor builds them): baked by the callback,
        // which returns the asset name; the reference handed back points at the source file.
        public Func<string, OpaqueDataDictionary, string> NestedTexture;
        private readonly System.Collections.Generic.Dictionary<string, string> textureNames =
            new System.Collections.Generic.Dictionary<string, string>(StringComparer.Ordinal);

        public string TextureAssetName(string filename) =>
            textureNames.TryGetValue(Path.GetFullPath(filename), out var name) ? name : throw new InvalidOperationException("texture not built: " + filename);

        public override TOutput BuildAndLoadAsset<TInput, TOutput>(ExternalReference<TInput> sourceAsset, string processorName, OpaqueDataDictionary processorParameters, string importerName)
            => throw new NotSupportedException("nested asset builds are not supported yet: " + sourceAsset.Filename);

        public override ExternalReference<TOutput> BuildAsset<TInput, TOutput>(ExternalReference<TInput> sourceAsset, string processorName, OpaqueDataDictionary processorParameters, string importerName, string assetName)
        {
            if (NestedTexture == null || (processorName != null && processorName != "TextureProcessor"))
                throw new NotSupportedException("nested asset build with " + processorName + ": " + sourceAsset.Filename);
            var full = Path.GetFullPath(sourceAsset.Filename);
            textureNames[full] = NestedTexture(full, processorParameters ?? new OpaqueDataDictionary());
            // XNB content: the reference names the built asset as MonoGame's writer expects it,
            // an .xnb under the output root (ContentWriter writes the name relative to the
            // referencing asset)
            if (OutputRoot != null)
                return new ExternalReference<TOutput>(Path.Combine(OutputRoot, textureNames[full] + ".xnb"));
            return new ExternalReference<TOutput>(full);
        }

        // For XNB content: where the package's asset names are rooted, as MonoGame's output directory.
        public string OutputRoot;

        // MaterialProcessor and the like, by name, with the given parameters.
        public override TOutput Convert<TInput, TOutput>(TInput input, string processorName, OpaqueDataDictionary processorParameters)
        {
            var type = typeof(Microsoft.Xna.Framework.Content.Pipeline.Processors.ModelProcessor).Assembly.GetTypes()
                .FirstOrDefault(t => t.Name == processorName && typeof(IContentProcessor).IsAssignableFrom(t));
            if (type == null) throw new NotSupportedException("processor " + processorName);
            var processor = (IContentProcessor)Activator.CreateInstance(type);
            if (processorParameters != null)
                foreach (var p in processorParameters)
                {
                    var property = type.GetProperty(p.Key);
                    if (property == null || !property.CanWrite || p.Value == null) continue;
                    var value = p.Value;
                    if (!property.PropertyType.IsInstanceOfType(value))
                        value = System.ComponentModel.TypeDescriptor.GetConverter(property.PropertyType).ConvertFrom(null, System.Globalization.CultureInfo.InvariantCulture, value.ToString());
                    property.SetValue(processor, value);
                }
            return (TOutput)processor.Process(input, this);
        }
    }
}
