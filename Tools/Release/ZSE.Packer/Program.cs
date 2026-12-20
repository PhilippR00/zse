using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using ZSE.Launcher.Core;

namespace ZSE.Packer
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            try
            {
                if (args.Length == 0 || Array.Exists(args, a => a.Equals("--help", StringComparison.OrdinalIgnoreCase) || a.Equals("-h", StringComparison.OrdinalIgnoreCase)))
                {
                    PrintUsage();
                    return 0;
                }

                var options = new DeltaPackOptions();
                var customExcludes = new List<string>();
                string? statsJsonPath = null;

                for (int i = 0; i < args.Length; i++)
                {
                    string arg = args[i];
                    if (arg.Equals("--input", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        options.InputDirectory = args[++i];
                    }
                    else if (arg.Equals("--output", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        options.OutputDirectory = args[++i];
                    }
                    else if (arg.Equals("--version", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        options.Version = args[++i];
                    }
                    else if (arg.Equals("--download-base-url", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        options.DownloadBaseUrl = args[++i];
                    }
                    else if (arg.Equals("--release-tag", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        options.ReleaseTag = args[++i];
                    }
                    else if (arg.Equals("--previous-index", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        options.PreviousIndexPath = args[++i];
                    }
                    else if (arg.Equals("--full-baseline", StringComparison.OrdinalIgnoreCase))
                    {
                        options.FullBaseline = true;
                    }
                    else if (arg.Equals("--chunk-size", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        if (!int.TryParse(args[++i], NumberStyles.Integer, CultureInfo.InvariantCulture, out int chunkSize) || chunkSize <= 0)
                        {
                            Console.Error.WriteLine("ERROR: --chunk-size must be a positive integer.");
                            return 2;
                        }

                        options.ChunkSizeBytes = chunkSize;
                    }
                    else if (arg.Equals("--exclude-dir", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        customExcludes.Add(args[++i]);
                    }
                    else if (arg.Equals("--stats-json", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        statsJsonPath = args[++i];
                    }
                    else
                    {
                        Console.Error.WriteLine($"ERROR: Unknown or incomplete argument '{arg}'.");
                        PrintUsage();
                        return 2;
                    }
                }

                if (customExcludes.Count > 0)
                {
                    options.ExcludedDirectoryPatterns = customExcludes;
                }

                DeltaPackResult result = DeltaPacker.Pack(options);

                double rawMb = result.RawTotalBytes / (1024.0 * 1024.0);
                double packMb = result.PackSizeBytes / (1024.0 * 1024.0);
                double indexKb = result.IndexSizeBytes / 1024.0;
                double ratioPct = result.RawTotalBytes > 0 ? (result.PackSizeBytes * 100.0) / result.RawTotalBytes : 0.0;

                Console.WriteLine(string.Format(
                    CultureInfo.InvariantCulture,
                    "[ZSE.Packer] Version {0} (baseline: {1}, chunk: {2} B)",
                    result.Version,
                    string.IsNullOrEmpty(result.BaselineVersion) ? "full-baseline" : result.BaselineVersion,
                    result.ChunkSizeBytes));
                Console.WriteLine(string.Format(
                    CultureInfo.InvariantCulture,
                    "[ZSE.Packer] Files: total={0} | added={1}, changed={2}, removed={3}, unchanged={4}",
                    result.FilesTotal,
                    result.FilesAdded,
                    result.FilesChanged,
                    result.FilesRemoved,
                    result.FilesUnchanged));
                Console.WriteLine(string.Format(
                    CultureInfo.InvariantCulture,
                    "[ZSE.Packer] Chunks: new={0}, reused_prev={1}, dedup_in_build={2} (unique={3}, refs={4}, packs={5})",
                    result.ChunksNew,
                    result.ChunksReusedFromPrevious,
                    result.ChunksDeduplicatedInBuild,
                    result.ChunksUniqueTotal,
                    result.ChunksTotalReferences,
                    result.PacksReferencedCount));
                Console.WriteLine(string.Format(
                    CultureInfo.InvariantCulture,
                    "[ZSE.Packer] Size: pack={0:F2} MB vs raw={1:F2} MB ({2:F2}% of raw) | index={3:F1} KB",
                    packMb,
                    rawMb,
                    ratioPct,
                    indexKb));

                if (!string.IsNullOrWhiteSpace(statsJsonPath))
                {
                    string? dir = Path.GetDirectoryName(Path.GetFullPath(statsJsonPath));
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }

                    var jsonOpts = new JsonSerializerOptions { WriteIndented = true };
                    string json = JsonSerializer.Serialize(result, jsonOpts) + "\n";
                    File.WriteAllText(statsJsonPath, json, new UTF8Encoding(false));
                }

                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[ZSE.Packer] ERROR: {ex.Message}");
                return 1;
            }
        }

        private static void PrintUsage()
        {
            Console.WriteLine("ZSE.Packer — 64-KB Content-Addressed Delta Release Packer");
            Console.WriteLine("Usage:");
            Console.WriteLine("  ZSE.Packer --input <buildDir> --output <outDir> --version <semver> --download-base-url <url>");
            Console.WriteLine("             [--release-tag <vX.Y.Z>] [--previous-index <ZSE_Chunks_*.json.gz>]");
            Console.WriteLine("             [--full-baseline] [--chunk-size 65536] [--exclude-dir <pattern>] [--stats-json <path>]");
        }
    }
}
