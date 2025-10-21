using System.Collections.Generic;

namespace MedCompanion.Models
{
    /// <summary>
    /// Configuration d'un prompt (version par défaut + version personnalisée)
    /// </summary>
    public class PromptConfig
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Module { get; set; } = string.Empty; // "OpenAI", "Letter", "Attestation", etc.
        public string DefaultPrompt { get; set; } = string.Empty;
        public string? CustomPrompt { get; set; }
        public bool IsCustomActive { get; set; } = false;
        
        /// <summary>
        /// Retourne le prompt actif (custom si activé, sinon default)
        /// </summary>
        public string ActivePrompt => IsCustomActive && !string.IsNullOrEmpty(CustomPrompt) 
            ? CustomPrompt 
            : DefaultPrompt;
    }
    
    /// <summary>
    /// Configuration complète de tous les prompts
    /// </summary>
    public class PromptsConfiguration
    {
        public Dictionary<string, PromptConfig> Prompts { get; set; } = new();
    }
}
