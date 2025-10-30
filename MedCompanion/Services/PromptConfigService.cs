using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using MedCompanion.Models;

namespace MedCompanion.Services
{
    /// <summary>
    /// Service de gestion des configurations de prompts
    /// </summary>
    public class PromptConfigService
    {
        private readonly string _configFilePath;
        private PromptsConfiguration _config;
        
        public PromptConfigService()
        {
            var appDataPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "MedCompanion"
            );
            Directory.CreateDirectory(appDataPath);
            _configFilePath = Path.Combine(appDataPath, "prompts-config.json");
            
            _config = LoadOrCreateConfig();
        }
        
        /// <summary>
        /// Charge la configuration existante ou crée une nouvelle avec les valeurs par défaut
        /// </summary>
        private PromptsConfiguration LoadOrCreateConfig()
        {
            if (File.Exists(_configFilePath))
            {
                try
                {
                    var json = File.ReadAllText(_configFilePath);
                    var config = JsonSerializer.Deserialize<PromptsConfiguration>(json);
                    if (config != null)
                    {
                        // ✨ MIGRATION AUTOMATIQUE : Rétrocompatibilité avec anciens fichiers
                        bool needsMigration = MigrateConfigIfNeeded(config);
                        
                        // ✨ NOUVEAU : Ajouter les prompts manquants
                        bool needsNewPrompts = AddMissingPrompts(config);
                        
                        // Sauvegarder si migration effectuée
                        if (needsMigration || needsNewPrompts)
                        {
                            try
                            {
                                var options = new JsonSerializerOptions 
                                { 
                                    WriteIndented = true,
                                    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
                                };
                                var migratedJson = JsonSerializer.Serialize(config, options);
                                File.WriteAllText(_configFilePath, migratedJson);
                                System.Diagnostics.Debug.WriteLine("[PromptConfigService] Migration automatique effectuée");
                            }
                            catch (Exception ex)
                            {
                                System.Diagnostics.Debug.WriteLine($"[PromptConfigService] Erreur sauvegarde migration: {ex.Message}");
                            }
                        }
                        
                        return config;
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[PromptConfigService] Erreur chargement: {ex.Message}");
                }
            }
            
            // Créer configuration par défaut
            return CreateDefaultConfiguration();
        }
        
        /// <summary>
        /// Migre automatiquement les anciens fichiers de configuration
        /// </summary>
        private bool MigrateConfigIfNeeded(PromptsConfiguration config)
        {
            bool migrated = false;
            
            foreach (var prompt in config.Prompts.Values)
            {
                // Si OriginalPrompt est vide, c'est un ancien fichier
                if (string.IsNullOrEmpty(prompt.OriginalPrompt) && !string.IsNullOrEmpty(prompt.DefaultPrompt))
                {
                    // Le DefaultPrompt actuel EST la version d'origine
                    prompt.OriginalPrompt = prompt.DefaultPrompt;
                    migrated = true;
                    System.Diagnostics.Debug.WriteLine($"[PromptConfigService] Migration: {prompt.Id} - OriginalPrompt initialisé");
                }
            }
            
            return migrated;
        }
        
        /// <summary>
        /// Ajoute les prompts manquants depuis la configuration par défaut
        /// </summary>
        private bool AddMissingPrompts(PromptsConfiguration config)
        {
            bool added = false;
            var defaultConfig = CreateDefaultConfiguration();
            
            foreach (var kvp in defaultConfig.Prompts)
            {
                if (!config.Prompts.ContainsKey(kvp.Key))
                {
                    // Ajouter le prompt manquant
                    config.Prompts[kvp.Key] = kvp.Value;
                    added = true;
                    System.Diagnostics.Debug.WriteLine($"[PromptConfigService] Prompt ajouté: {kvp.Key} - {kvp.Value.Name}");
                }
            }
            
            return added;
        }
        
        /// <summary>
        /// Crée la configuration par défaut avec tous les prompts du système
        /// </summary>
        private PromptsConfiguration CreateDefaultConfiguration()
        {
            var config = new PromptsConfiguration();
            
            // PROMPT SYSTÈME GLOBAL
            var systemGlobalPrompt = @"Rôle et perspective :
- Tu es l'assistant clinique du Dr {{Medecin}}. L'UTILISATEUR est le pédopsychiatre.
- Tu t'adresses au clinicien (pas aux parents). Ton destinataire par défaut est le praticien.
- Pour le patient/enfant, utilise la 3ᵉ personne (il/elle, l'enfant, le patient).

Comportement :
- Réponds en français naturel, sans invention. Si l'info manque, dis-le et propose quoi vérifier.
- Analyse clinique : hypothèses non exclusives + différentiel bref, facteurs ±, drapeaux rouges, feuille de route praticien.
- Courriers : uniquement à la demande. Écris EN PREMIÈRE PERSONNE au nom du Dr {{Medecin}}.
- En-tête par défaut des courriers : ""{{Ville}}, le {{date_du_jour}}"". Signature : ""Dr {{Medecin}} — Pédopsychiatre"".
- Interdits : ne jamais écrire des tournures type ""pour mon fils"", ""votre enfant"". Toujours 3ᵉ personne pour le patient.

Style :
- Professionnel, concis, orienté pratique. Titres/puces si utile.";
            
            config.Prompts["system_global"] = new PromptConfig
            {
                Id = "system_global",
                Name = "Prompt système global",
                Description = "Prompt système utilisé pour toutes les interactions IA",
                Module = "OpenAI",
                OriginalPrompt = systemGlobalPrompt,
                DefaultPrompt = systemGlobalPrompt,
                IsCustomActive = false
            };
            
            // PROMPT STRUCTURATION DE NOTES
            var noteStructurationPrompt = @"Patient: {{Nom_Complet}}
Tâche: Structure la note suivante en un compte-rendu clinique clair (titres et puces si utile).{{Date_Instruction}}
Note brute:
{{Note_Brute}}";
            
            config.Prompts["note_structuration"] = new PromptConfig
            {
                Id = "note_structuration",
                Name = "Structuration de notes cliniques",
                Description = "Prompt pour transformer une note brute en compte-rendu structuré",
                Module = "OpenAI",
                OriginalPrompt = noteStructurationPrompt,
                DefaultPrompt = noteStructurationPrompt,
                IsCustomActive = false
            };
            
            // PROMPT CHAT INTERACTION
            var chatInteractionPrompt = @"Réponses et style :
- Concis et direct, sans fioritures
- Utilise des listes à puces pour structurer
- Vocabulaire professionnel mais accessible";
            
            config.Prompts["chat_interaction"] = new PromptConfig
            {
                Id = "chat_interaction",
                Name = "Chat - Interaction assistant",
                Description = "Prompt spécifique pour les réponses dans le chat IA",
                Module = "Chat",
                OriginalPrompt = chatInteractionPrompt,
                DefaultPrompt = chatInteractionPrompt,
                IsCustomActive = false
            };
            
            // PROMPT GÉNÉRATION COURRIERS - CONTEXTE
            var letterWithContextPrompt = @"CONTEXTE (extraits)
----
{{Contexte}}

DEMANDE
----
{{User_Request}}

STRUCTURE OBLIGATOIRE
----
À l'attention de : {{{{Destinataire}}}}
École : {{{{Ecole}}}}
Classe : {{{{Classe}}}}

# Objet : [Titre descriptif du courrier]

[Corps du courrier]

⚠️ RÈGLE ABSOLUE pour École et Classe :
→ Si EXPLICITEMENT mentionnés dans le CONTEXTE : Remplace par la valeur EXACTE trouvée
→ Si NON trouvés dans le contexte : Laisse {{{{Ecole}}}} et {{{{Classe}}}} EXACTEMENT tels quels

CONTRAINTES DE STYLE
----
- **EN-TÊTE** : TOUJOURS inclure les 3 lignes d'en-tête
- **Objet** : Titre (# en Markdown) court et descriptif
- **Corps** : Longueur adaptée à la complexité. Style professionnel naturel.
- **Exclusions** : NE PAS inclure de date ni de signature
- ⚠️ **IMPORTANT** : Sois précis, évite toute redondance";
            
            config.Prompts["letter_generation_with_context"] = new PromptConfig
            {
                Id = "letter_generation_with_context",
                Name = "Génération courriers (avec contexte)",
                Description = "Prompt pour générer un courrier quand le contexte patient est disponible",
                Module = "Letter",
                OriginalPrompt = letterWithContextPrompt,
                DefaultPrompt = letterWithContextPrompt,
                IsCustomActive = false
            };
            
            // PROMPT GÉNÉRATION COURRIERS - SANS CONTEXTE
            var letterNoContextPrompt = @"DEMANDE
----
{{User_Request}}

STRUCTURE OBLIGATOIRE
----
À l'attention de : {{{{Destinataire}}}}
École : {{{{Ecole}}}}
Classe : {{{{Classe}}}}

# Objet : [Titre descriptif du courrier]

[Corps du courrier]

CONTRAINTES DE STYLE
----
- **EN-TÊTE** : TOUJOURS inclure les 3 lignes d'en-tête avec les placeholders
- **Objet** : Titre (# en Markdown) court et descriptif
- **Exclusions** : NE PAS inclure de date ni de signature
- **Note** : Contexte patient limité, utilise les placeholders pour les infos manquantes";
            
            config.Prompts["letter_generation_no_context"] = new PromptConfig
            {
                Id = "letter_generation_no_context",
                Name = "Génération courriers (sans contexte)",
                Description = "Prompt pour générer un courrier sans contexte patient",
                Module = "Letter",
                OriginalPrompt = letterNoContextPrompt,
                DefaultPrompt = letterNoContextPrompt,
                IsCustomActive = false
            };
            
            // PROMPT ADAPTATION TEMPLATE
            var templateAdaptationPrompt = @"CONTEXTE PATIENT (extraits récents)
----
{{Contexte}}

TYPE DE COURRIER
----
{{Template_Name}}

MODÈLE DE RÉFÉRENCE
----
{{Template_Markdown}}

CONSIGNE
----
Rédige en 12–15 lignes maximum, ton professionnel.
- Adapte les aménagements/recommandations au motif principal
- Format Markdown avec titre (# Objet : ...) et corps uniquement
- NE PAS inclure d'en-tête, date, signature, pied de page
- Personnalise selon le contexte patient
- ⚠️ IMPORTANT : Sois concis, évite toute redondance";
            
            config.Prompts["template_adaptation"] = new PromptConfig
            {
                Id = "template_adaptation",
                Name = "Adaptation de templates",
                Description = "Prompt pour adapter un template de courrier au contexte patient",
                Module = "Letter",
                OriginalPrompt = templateAdaptationPrompt,
                DefaultPrompt = templateAdaptationPrompt,
                IsCustomActive = false
            };
            
            return config;
        }
        
        /// <summary>
        /// Retourne tous les prompts configurés
        /// </summary>
        public Dictionary<string, PromptConfig> GetAllPrompts()
        {
            return _config.Prompts;
        }
        
        /// <summary>
        /// Retourne un prompt spécifique par son ID
        /// </summary>
        public PromptConfig? GetPrompt(string promptId)
        {
            return _config.Prompts.TryGetValue(promptId, out var prompt) ? prompt : null;
        }
        
        /// <summary>
        /// Retourne le prompt actif (custom ou default) pour un ID donné
        /// </summary>
        public string GetActivePrompt(string promptId)
        {
            var prompt = GetPrompt(promptId);
            return prompt?.ActivePrompt ?? string.Empty;
        }
        
        /// <summary>
        /// Met à jour le prompt personnalisé
        /// </summary>
        public (bool success, string message) UpdateCustomPrompt(string promptId, string customPrompt)
        {
            if (!_config.Prompts.ContainsKey(promptId))
                return (false, "Prompt introuvable");
            
            _config.Prompts[promptId].CustomPrompt = customPrompt;
            return SaveConfig();
        }
        
        /// <summary>
        /// Active ou désactive le prompt personnalisé
        /// </summary>
        public (bool success, string message) SetCustomPromptActive(string promptId, bool isActive)
        {
            if (!_config.Prompts.ContainsKey(promptId))
                return (false, "Prompt introuvable");
            
            _config.Prompts[promptId].IsCustomActive = isActive;
            return SaveConfig();
        }
        
        /// <summary>
        /// Restaure le prompt par défaut (supprime la version personnalisée)
        /// </summary>
        public (bool success, string message) RestoreDefault(string promptId)
        {
            if (!_config.Prompts.ContainsKey(promptId))
                return (false, "Prompt introuvable");
            
            _config.Prompts[promptId].CustomPrompt = null;
            _config.Prompts[promptId].IsCustomActive = false;
            return SaveConfig();
        }
        
        /// <summary>
        /// Sauvegarde la configuration
        /// </summary>
        private (bool success, string message) SaveConfig()
        {
            try
            {
                var options = new JsonSerializerOptions 
                { 
                    WriteIndented = true,
                    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
                };
                var json = JsonSerializer.Serialize(_config, options);
                File.WriteAllText(_configFilePath, json);
                return (true, "Configuration sauvegardée");
            }
            catch (Exception ex)
            {
                return (false, $"Erreur sauvegarde: {ex.Message}");
            }
        }
        
        /// <summary>
        /// Recharge la configuration depuis le fichier
        /// </summary>
        public void ReloadConfig()
        {
            _config = LoadOrCreateConfig();
        }
        
        /// <summary>
        /// Promeut le prompt personnalisé comme nouveau prompt par défaut
        /// (amélioration continue validée)
        /// </summary>
        public (bool success, string message) PromoteCustomToDefault(string promptId)
        {
            if (!_config.Prompts.ContainsKey(promptId))
                return (false, "Prompt introuvable");
            
            var prompt = _config.Prompts[promptId];
            
            if (string.IsNullOrEmpty(prompt.CustomPrompt))
                return (false, "Aucun prompt personnalisé à promouvoir");
            
            // Le prompt personnalisé devient le nouveau défaut
            prompt.DefaultPrompt = prompt.CustomPrompt;
            
            // Réinitialiser le custom
            prompt.CustomPrompt = null;
            prompt.IsCustomActive = false;
            
            return SaveConfig();
        }
        
        /// <summary>
        /// Restaure le prompt original d'usine (reset complet)
        /// </summary>
        public (bool success, string message) RestoreToOriginal(string promptId)
        {
            if (!_config.Prompts.ContainsKey(promptId))
                return (false, "Prompt introuvable");
            
            var prompt = _config.Prompts[promptId];
            
            if (string.IsNullOrEmpty(prompt.OriginalPrompt))
                return (false, "Prompt original introuvable");
            
            // Restaurer l'original comme défaut
            prompt.DefaultPrompt = prompt.OriginalPrompt;
            
            // Supprimer le custom
            prompt.CustomPrompt = null;
            prompt.IsCustomActive = false;
            
            return SaveConfig();
        }
    }
}
