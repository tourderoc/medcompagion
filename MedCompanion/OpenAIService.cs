using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using MedCompanion.Models;
using MedCompanion.Services;
using MedCompanion.Services.LLM;

namespace MedCompanion
{
    public class OpenAIService
    {
        private readonly LLMServiceFactory _llmFactory;
        private readonly AppSettings _settings;
        private readonly PromptConfigService _promptConfig;

        public OpenAIService(LLMServiceFactory llmFactory)
        {
            _llmFactory = llmFactory;
            _settings = new AppSettings();
            _promptConfig = new PromptConfigService();
        }
        
        /// <summary>
        /// Récupère le provider LLM actuellement actif (permet le changement dynamique)
        /// </summary>
        private ILLMService GetCurrentLLM()
        {
            return _llmFactory.GetCurrentProvider();
        }

        private string BuildSystemPrompt()
        {
            var medecin = _settings.Medecin;
            var ville = _settings.Ville;

            // IMPORTANT : Recharger la configuration pour prendre en compte les modifications récentes
            _promptConfig.ReloadConfig();
            
            // Récupérer le prompt depuis la configuration
            var promptTemplate = _promptConfig.GetActivePrompt("system_global");
            
            // Remplacer les variables
            var prompt = promptTemplate
                .Replace("{{Medecin}}", medecin)
                .Replace("{{Ville}}", ville);

            return prompt;
        }

        public bool IsApiKeyConfigured()
        {
            // Déléguer la vérification au LLM service actuel
            return GetCurrentLLM().IsConfigured();
        }

        public async Task<(bool success, string result)> StructurerNoteAsync(string nomComplet, string noteBrute)
        {
            if (!IsApiKeyConfigured())
            {
                return (false, "LLM non configuré. Vérifiez la configuration dans la barre LLM.");
            }

            if (string.IsNullOrWhiteSpace(nomComplet) || string.IsNullOrWhiteSpace(noteBrute))
            {
                return (false, "Le nom complet et la note brute sont requis.");
            }

            try
            {
                // Vérifier si une date est déjà présente dans la note brute
                var hasDate = System.Text.RegularExpressions.Regex.IsMatch(
                    noteBrute, 
                    @"(date|entretien|consultation|rendez-vous|rdv).*\d{1,2}[\/\-\.]\d{1,2}[\/\-\.]\d{2,4}",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase
                );
                
                var dateInstruction = hasDate 
                    ? "" 
                    : $"\n\nIMPORTANT: Aucune date de consultation n'est mentionnée dans la note brute. Utilise automatiquement la date d'aujourd'hui ({DateTime.Now:dd/MM/yyyy}) comme date de l'entretien dans le compte-rendu.";
                
                // Récupérer le prompt depuis la configuration
                var promptTemplate = _promptConfig.GetActivePrompt("note_structuration");
                
                // Remplacer les variables
                var userPrompt = promptTemplate
                    .Replace("{{Nom_Complet}}", nomComplet)
                    .Replace("{{Date_Instruction}}", dateInstruction)
                    .Replace("{{Note_Brute}}", noteBrute);

                // Utiliser le LLM service unifié (provider actuel)
                var systemPrompt = BuildSystemPrompt();
                var messages = new List<(string role, string content)>
                {
                    ("user", userPrompt)
                };
                var (success, result, error) = await GetCurrentLLM().ChatAsync(systemPrompt, messages);

                return (success, result ?? error ?? "Aucun contenu retourné.");
            }
            catch (Exception ex)
            {
                return (false, $"Erreur inattendue: {ex.Message}");
            }
        }

        public async Task<(bool success, string result)> ChatAvecContexteAsync(
            string contexte, 
            string question, 
            List<ChatExchange>? historique = null,
            string? customSystemPrompt = null)
        {
            if (!IsApiKeyConfigured())
            {
                return (false, "LLM non configuré. Vérifiez la configuration dans la barre LLM.");
            }

            if (string.IsNullOrWhiteSpace(question))
            {
                return (false, "La question est requise.");
            }

            try
            {
                // IMPORTANT: Toujours utiliser le prompt système global comme base
                var systemPrompt = customSystemPrompt ?? BuildSystemPrompt();

                // Construire le userPrompt avec contexte et historique
                var userPromptBuilder = new StringBuilder();

                // Ajouter l'historique des 3 derniers échanges (max)
                if (historique != null && historique.Count > 0)
                {
                    var recentHistory = historique.TakeLast(3);
                    userPromptBuilder.AppendLine("HISTORIQUE RÉCENT");
                    userPromptBuilder.AppendLine("-------------------");
                    foreach (var exchange in recentHistory)
                    {
                        userPromptBuilder.AppendLine($"Q: {exchange.Question}");
                        userPromptBuilder.AppendLine($"R: {exchange.Response}");
                        userPromptBuilder.AppendLine();
                    }
                }

                // Ajouter le contexte
                if (!string.IsNullOrWhiteSpace(contexte))
                {
                    userPromptBuilder.AppendLine("CONTEXTE (extraits)");
                    userPromptBuilder.AppendLine("-------------------");
                    userPromptBuilder.AppendLine(contexte);
                    userPromptBuilder.AppendLine();
                }

                // Ajouter la question actuelle
                userPromptBuilder.AppendLine("QUESTION");
                userPromptBuilder.AppendLine("-------------------");
                userPromptBuilder.AppendLine(question);

                var userPrompt = userPromptBuilder.ToString();

                // Utiliser le LLM service unifié (provider actuel)
                var messages = new List<(string role, string content)>
                {
                    ("user", userPrompt)
                };
                var (success, result, error) = await GetCurrentLLM().ChatAsync(systemPrompt, messages);

                return (success, result ?? error ?? "Aucun contenu retourné.");
            }
            catch (Exception ex)
            {
                return (false, $"Erreur inattendue: {ex.Message}");
            }
        }

        /// <summary>
        /// Génère du texte à partir d'un prompt personnalisé (pour synthèses, etc.)
        /// </summary>
        public async Task<(bool success, string result, string? error)> GenerateTextAsync(string prompt, int maxTokens = 3000)
        {
            if (!IsApiKeyConfigured())
            {
                return (false, "", "LLM non configuré. Vérifiez la configuration dans la barre LLM.");
            }

            if (string.IsNullOrWhiteSpace(prompt))
            {
                return (false, "", "Le prompt est requis.");
            }

            try
            {
                var systemPrompt = BuildSystemPrompt();
                
                // Utiliser le LLM service unifié (provider actuel)
                var messages = new List<(string role, string content)>
                {
                    ("user", prompt)
                };
                var (success, result, error) = await GetCurrentLLM().ChatAsync(systemPrompt, messages);

                if (success)
                {
                    return (true, result ?? "", null);
                }
                else
                {
                    return (false, "", error ?? result ?? "Erreur inconnue");
                }
            }
            catch (Exception ex)
            {
                return (false, "", $"Erreur inattendue: {ex.Message}");
            }
        }
    }
}
