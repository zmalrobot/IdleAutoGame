using System.Text.Json;
using IdleAutoGame.Core.Enums;
using IdleAutoGame.Core.Interfaces;
using IdleAutoGame.Core.Models;

namespace IdleAutoGame.Infrastructure.Llm;

/// <summary>
/// Model catalog backed by a JSON file with embedded fallback profiles and curated GGUF vision models per RAM tier.
/// </summary>
public sealed class JsonModelCatalog : IModelCatalog
{
    private readonly string _catalogPath;
    private readonly List<ModelProfile> _models = new();
    private readonly List<LocalModel> _localModels = new();

    /// <summary>
    /// Legacy model ID mapping table for backwards-compatibility migrations.
    /// Maps deprecated model identifiers directly to their modern vision/multimodal equivalents.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> LegacyModelAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        // 8 GB tier — retired IDs resolve to the lightweight 2026 models.
        // NOTE: no key may be a current catalog ID, or MigrateModelId would
        // rewrite valid selections into retired ones.
        ["moondream2-2b-q4"] = "qwen3-vl-4b-instruct",
        ["qwen2-vl-2b-q4"] = "minicpm-v-4.6",
        ["qwen2.5-vl-3b-q4"] = "qwen3-vl-4b-instruct",
        ["qwen2.5-vl-3b-instruct"] = "qwen3-vl-4b-instruct",
        ["qwen3-vl-2b-instruct"] = "qwen3-vl-4b-instruct",
        ["gemma-2-2b-it-q4"] = "qwen3-vl-4b-instruct",
        ["gemma-4-e2b-it"] = "qwen3-vl-4b-instruct",
        ["smolvlm2-2.2b-instruct"] = "minicpm-v-4.6",

        // 16 GB tier — retired IDs resolve to the mid-range 2026 models.
        ["qwen2-vl-7b-q4"] = "qwen3-vl-8b-instruct",
        ["qwen2.5-vl-7b-q4"] = "qwen3-vl-8b-instruct",
        ["qwen2.5-vl-7b-q6"] = "qwen3-vl-8b-instruct",
        ["qwen2.5-vl-7b-instruct"] = "qwen3-vl-8b-instruct",
        ["internvl3-8b-instruct"] = "internvl3.5-8b",
        ["internvl2.5-8b-instruct"] = "internvl3.5-8b",
        ["minicpm-v-2.6-8b-q4"] = "qwen3-vl-8b-instruct",
        ["llava-v1.6-7b-q4"] = "internvl3.5-8b",
        ["llama-3.2-11b-vision-q4"] = "qwen3-vl-8b-instruct",
        ["gemma-4-e4b-it"] = "qwen3-vl-8b-instruct",

        // 32 GB+ tier — retired IDs resolve to the frontier 2026 models.
        ["qwen2.5-vl-32b-q4"] = "internvl3.5-14b",
        ["qwen2.5-vl-72b-q4"] = "qwen3-vl-30b-a3b-instruct",
        ["qwen2.5-vl-72b-instruct"] = "qwen3-vl-30b-a3b-instruct",
        ["internvl2.5-26b-instruct"] = "internvl3.5-14b",
        ["qwen3-vl-32b-instruct"] = "internvl3.5-14b",
        ["gemma-4-26b-a4b-it"] = "internvl3.5-14b"
    };

    private static readonly LocalModel[] DefaultLocalModels =
    [
        // =====================================================================
        // === Tier 8 GB (Entry — RAM <= 8 GB) ===
        // =====================================================================
        new LocalModel
        {
            Id = "qwen3-vl-4b-instruct",
            Name = "Qwen3-VL 4B Instruct",
            DisplayName = "Qwen3-VL 4B (Top Mobile UI / Fast)",
            Provider = "LLamaSharp",
            Architecture = "qwen3vl",
            Quantization = "Q4_K_M",
            ParameterCount = "4B",
            ContextLength = 8192,
            FileSize = 2_497_281_664L,
            RamRequirementMb = 4096,
            RecommendedRamRange = "4 - 8 GB",
            RamTier = RamTier.Tier8Gb,
            DownloadUrl = "https://huggingface.co/Qwen/Qwen3-VL-4B-Instruct-GGUF/resolve/main/Qwen3VL-4B-Instruct-Q4_K_M.gguf",
            RequiresMmproj = true,
            MmprojFileName = "mmproj-Qwen3VL-4B-Instruct-F16.gguf",
            MmprojDownloadUrl = "https://huggingface.co/Qwen/Qwen3-VL-4B-Instruct-GGUF/resolve/main/mmproj-Qwen3VL-4B-Instruct-F16.gguf",
            MmprojFileSize = 836_180_256L,
            MmprojVersion = "3.0",
            SupportsVision = true,
            SupportsJsonSchema = true,
            Version = "3.0",
            LicenseName = "Apache-2.0",
            LicenseUrl = "https://www.apache.org/licenses/LICENSE-2.0",
            SpeedTier = SpeedTier.Fast,
            QualityTier = QualityTier.High,
            Description = "Latest-generation Qwen vision-language model for GUI agents. Precise element grounding, sharp OCR and strict JSON output in a lightweight package."
        },
        new LocalModel
        {
            Id = "minicpm-v-4.6",
            Name = "MiniCPM-V 4.6",
            DisplayName = "MiniCPM-V 4.6 1.3B (Ultra-Lightweight / Budget)",
            Provider = "LLamaSharp",
            Architecture = "minicpmv",
            Quantization = "Q4_K_M",
            ParameterCount = "1.3B",
            ContextLength = 8192,
            FileSize = 529_101_504L,
            RamRequirementMb = 3072,
            RecommendedRamRange = "4 - 8 GB",
            RamTier = RamTier.Tier8Gb,
            DownloadUrl = "https://huggingface.co/openbmb/MiniCPM-V-4.6-gguf/resolve/main/MiniCPM-V-4_6-Q4_K_M.gguf",
            RequiresMmproj = true,
            // Local name is prefixed with the model id: upstream ships a generic
            // "mmproj-model-f16.gguf" shared with other repos, and the storage
            // directory is flat, so a collision would overwrite other projectors.
            MmprojFileName = "minicpm-v-4.6-mmproj-model-f16.gguf",
            MmprojDownloadUrl = "https://huggingface.co/openbmb/MiniCPM-V-4.6-gguf/resolve/main/mmproj-model-f16.gguf",
            MmprojFileSize = 1_108_746_944L,
            MmprojVersion = "4.6",
            SupportsVision = true,
            SupportsJsonSchema = true,
            Version = "4.6",
            LicenseName = "Apache-2.0",
            LicenseUrl = "https://www.apache.org/licenses/LICENSE-2.0",
            SpeedTier = SpeedTier.Fast,
            QualityTier = QualityTier.Medium,
            Description = "Ultra-light 1.3B vision model with a 256K context window and standard GGUF conversion. Fast on-screen understanding for low-memory machines."
        },

        // =====================================================================
        // === Tier 16 GB (Balanced — RAM 8–16 GB) ===
        // =====================================================================
        new LocalModel
        {
            Id = "qwen3-vl-8b-instruct",
            Name = "Qwen3-VL 8B Instruct",
            DisplayName = "Qwen3-VL 8B (Gold Standard GUI Agent)",
            Provider = "LLamaSharp",
            Architecture = "qwen3vl",
            Quantization = "Q4_K_M",
            ParameterCount = "8B",
            ContextLength = 8192,
            FileSize = 5_027_784_800L,
            RamRequirementMb = 8192,
            RecommendedRamRange = "8 - 16 GB",
            RamTier = RamTier.Tier16Gb,
            DownloadUrl = "https://huggingface.co/Qwen/Qwen3-VL-8B-Instruct-GGUF/resolve/main/Qwen3VL-8B-Instruct-Q4_K_M.gguf",
            RequiresMmproj = true,
            MmprojFileName = "mmproj-Qwen3VL-8B-Instruct-F16.gguf",
            MmprojDownloadUrl = "https://huggingface.co/Qwen/Qwen3-VL-8B-Instruct-GGUF/resolve/main/mmproj-Qwen3VL-8B-Instruct-F16.gguf",
            MmprojFileSize = 1_159_029_824L,
            MmprojVersion = "3.0",
            SupportsVision = true,
            SupportsJsonSchema = true,
            Version = "3.0",
            LicenseName = "Apache-2.0",
            LicenseUrl = "https://www.apache.org/licenses/LICENSE-2.0",
            SpeedTier = SpeedTier.Medium,
            QualityTier = QualityTier.High,
            Description = "Strong open-source GUI agent model with native long-context support. Excellent spatial reasoning, on-screen text reading and reliable structured JSON control flow."
        },
        new LocalModel
        {
            Id = "internvl3.5-8b",
            Name = "InternVL3.5-8B",
            DisplayName = "InternVL 3.5 8B (Dynamic High-Res Tiling)",
            Provider = "LLamaSharp",
            Architecture = "internvl",
            Quantization = "Q4_K_M",
            ParameterCount = "8B",
            ContextLength = 8192,
            FileSize = 5_027_780_512L,
            RamRequirementMb = 9216,
            RecommendedRamRange = "10 - 16 GB",
            RamTier = RamTier.Tier16Gb,
            DownloadUrl = "https://huggingface.co/lmstudio-community/InternVL3_5-8B-GGUF/resolve/main/InternVL3_5-8B-Q4_K_M.gguf",
            RequiresMmproj = true,
            // Local name is prefixed with the model id: upstream ships a generic
            // "mmproj-model-f16.gguf" shared with other repos, and the storage
            // directory is flat, so a collision would overwrite other projectors.
            MmprojFileName = "internvl3.5-8b-mmproj-model-f16.gguf",
            MmprojDownloadUrl = "https://huggingface.co/lmstudio-community/InternVL3_5-8B-GGUF/resolve/main/mmproj-model-f16.gguf",
            MmprojFileSize = 678_065_568L,
            MmprojVersion = "3.5",
            SupportsVision = true,
            SupportsJsonSchema = true,
            Version = "3.5",
            LicenseName = "Apache-2.0",
            LicenseUrl = "https://www.apache.org/licenses/LICENSE-2.0",
            SpeedTier = SpeedTier.Medium,
            QualityTier = QualityTier.High,
            Description = "Frontier open-source multimodal model with dynamic high-resolution tiling and GUI interaction skills. Superior at detecting micro-icons, badges and fine UI details."
        },

        // =====================================================================
        // === Tier 32 GB+ (Performance — RAM 16–32+ GB) ===
        // =====================================================================
        new LocalModel
        {
            Id = "qwen3-vl-30b-a3b-instruct",
            Name = "Qwen3-VL 30B-A3B Instruct",
            DisplayName = "Qwen3-VL 30B-A3B (Frontier Multimodal Reasoning)",
            Provider = "LLamaSharp",
            Architecture = "qwen3vl",
            Quantization = "Q4_K_M",
            ParameterCount = "30B-A3B",
            ContextLength = 8192,
            FileSize = 18_556_687_168L,
            RamRequirementMb = 24576,
            RecommendedRamRange = "24 - 48 GB",
            RamTier = RamTier.Tier32GbPlus,
            DownloadUrl = "https://huggingface.co/Qwen/Qwen3-VL-30B-A3B-Instruct-GGUF/resolve/main/Qwen3VL-30B-A3B-Instruct-Q4_K_M.gguf",
            RequiresMmproj = true,
            MmprojFileName = "mmproj-Qwen3VL-30B-A3B-Instruct-F16.gguf",
            MmprojDownloadUrl = "https://huggingface.co/Qwen/Qwen3-VL-30B-A3B-Instruct-GGUF/resolve/main/mmproj-Qwen3VL-30B-A3B-Instruct-F16.gguf",
            MmprojFileSize = 1_083_499_584L,
            MmprojVersion = "3.0",
            SupportsVision = true,
            SupportsJsonSchema = true,
            Version = "3.0",
            LicenseName = "Apache-2.0",
            LicenseUrl = "https://www.apache.org/licenses/LICENSE-2.0",
            SpeedTier = SpeedTier.Medium,
            QualityTier = QualityTier.High,
            Description = "Frontier MoE vision model with only 3B active parameters: deep visual reasoning and planning for complex multi-step automation."
        },
        new LocalModel
        {
            Id = "internvl3.5-14b",
            Name = "InternVL3.5-14B",
            DisplayName = "InternVL 3.5 14B (Dense High-Precision Vision)",
            Provider = "LLamaSharp",
            Architecture = "internvl",
            Quantization = "Q4_K_M",
            ParameterCount = "14B",
            ContextLength = 8192,
            FileSize = 9_001_749_952L,
            RamRequirementMb = 16384,
            RecommendedRamRange = "16 - 32 GB",
            RamTier = RamTier.Tier32GbPlus,
            DownloadUrl = "https://huggingface.co/lmstudio-community/InternVL3_5-14B-GGUF/resolve/main/InternVL3_5-14B-Q4_K_M.gguf",
            RequiresMmproj = true,
            // Local name is prefixed with the model id: upstream ships a generic
            // "mmproj-model-f16.gguf" shared with other repos, and the storage
            // directory is flat, so a collision would overwrite other projectors.
            MmprojFileName = "internvl3.5-14b-mmproj-model-f16.gguf",
            MmprojDownloadUrl = "https://huggingface.co/lmstudio-community/InternVL3_5-14B-GGUF/resolve/main/mmproj-model-f16.gguf",
            MmprojFileSize = 705_336_736L,
            MmprojVersion = "3.5",
            SupportsVision = true,
            SupportsJsonSchema = true,
            Version = "3.5",
            LicenseName = "Apache-2.0",
            LicenseUrl = "https://www.apache.org/licenses/LICENSE-2.0",
            SpeedTier = SpeedTier.Medium,
            QualityTier = QualityTier.High,
            Description = "High-precision dense vision model for demanding GUI automation. Sub-pixel spatial understanding, strong OCR and reliable JSON schemas."
        }
    ];

    // No pre-configured remote profiles ship with the app. The previous
    // "openai-gpt-4o-mini" entry was a placeholder that was never configured;
    // users supply their own OpenAI-compatible endpoint/key in the Remote panel.
    private static readonly ModelProfile[] RemoteProfiles = [];

    /// <summary>
    /// DefaultProfiles is programmatically generated from DefaultLocalModels plus remote profiles.
    /// This eliminates catalog divergence across the entire application.
    /// </summary>
    private static readonly ModelProfile[] DefaultProfiles =
        DefaultLocalModels
            .Select(lm => new ModelProfile
            {
                Id = lm.Id,
                Name = lm.DisplayName,
                Provider = lm.Provider,
                RequiredRamMb = lm.RamRequirementMb,
                RequiredVramMb = lm.RamRequirementMb / 2,
                QualityTier = lm.QualityTier,
                SpeedTier = lm.SpeedTier,
                SupportsVision = lm.SupportsVision,
                SupportsJsonSchema = lm.SupportsJsonSchema,
                IsLocal = true,
                FilePath = lm.FilePath,
                Description = lm.Description
            })
            .Concat(RemoteProfiles)
            .ToArray();

    /// <summary>
    /// Initializes a new instance of <see cref="JsonModelCatalog"/>.
    /// </summary>
    /// <param name="catalogPath">Optional path to custom models.json file.</param>
    public JsonModelCatalog(string? catalogPath = null)
    {
        _catalogPath = catalogPath ?? Path.Combine(AppContext.BaseDirectory, "models.json");
        LoadCatalog();
    }

    private void LoadCatalog()
    {
        _models.Clear();
        _localModels.Clear();

        if (File.Exists(_catalogPath))
        {
            try
            {
                var json = File.ReadAllText(_catalogPath);
                var options = new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                };
                var loaded = JsonSerializer.Deserialize<List<ModelProfile>>(json, options);
                if (loaded != null && loaded.Count > 0)
                {
                    _models.AddRange(loaded);
                }
            }
            catch
            {
                // Fallback to embedded defaults on corrupted file
            }
        }

        if (_models.Count == 0)
        {
            _models.AddRange(DefaultProfiles);
        }

        _localModels.AddRange(DefaultLocalModels);
    }

    /// <inheritdoc />
    public IReadOnlyList<ModelProfile> GetAllModels() => _models.AsReadOnly();

    /// <inheritdoc />
    public IReadOnlyList<ModelProfile> GetCompatibleModels(HardwareInfo hardware)
    {
        ArgumentNullException.ThrowIfNull(hardware);
        return _models.Where(m => m.IsCompatibleWith(hardware, out _)).ToList().AsReadOnly();
    }

    /// <inheritdoc />
    public ModelProfile? GetModel(string modelId)
    {
        ArgumentNullException.ThrowIfNull(modelId);
        var migrated = MigrateModelId(modelId);
        return _models.FirstOrDefault(m => string.Equals(m.Id, migrated, StringComparison.OrdinalIgnoreCase));
    }

    /// <inheritdoc />
    public IReadOnlyList<LocalModel> GetAllLocalModels() => _localModels.AsReadOnly();

    /// <inheritdoc />
    public RamTier DetermineRamTier(HardwareInfo hardware)
    {
        ArgumentNullException.ThrowIfNull(hardware);

        // Usable memory assessment:
        // >= 24 GB RAM -> Tier32GbPlus
        // >= 10 GB RAM -> Tier16Gb
        // < 10 GB RAM -> Tier8Gb
        if (hardware.TotalRamMb >= 24576)
        {
            return RamTier.Tier32GbPlus;
        }

        if (hardware.TotalRamMb >= 10240)
        {
            return RamTier.Tier16Gb;
        }

        return RamTier.Tier8Gb;
    }

    /// <inheritdoc />
    public LocalModel? GetLocalModel(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        var migrated = MigrateModelId(id);
        return _localModels.FirstOrDefault(m => string.Equals(m.Id, migrated, StringComparison.OrdinalIgnoreCase));
    }

    /// <inheritdoc />
    public string MigrateModelId(string modelId)
    {
        if (string.IsNullOrWhiteSpace(modelId))
        {
            return modelId;
        }

        if (LegacyModelAliases.TryGetValue(modelId, out var migrated))
        {
            return migrated;
        }

        return modelId;
    }
}
