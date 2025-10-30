using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using MedCompanion.Models;
using MedCompanion.Services;

namespace MedCompanion
{
    public class OpenAIService
    {
        private const string MODEL = "gpt-4o-mini";
        private const string ENDPOINT = "https://api.openai.com/v1/chat/completions";
        
        private readonly HttpClient _httpClient;
        private readonly string _apiKey;
        private readonly AppSettings _settings;
        private readonly PromptConfigService _promptConfig;

        public OpenAIService()
        {
            _apiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY") ?? string.Empty;
            _httpClient = new HttpClient();
            _settings = new AppSettings();
            _promptConfig = new PromptConfigService();
            
            if (!string.IsNullOrEmpty(_apiKey))
            {
                _httpClient.DefaultRequestHeaders.Add("Authorization", $"Bearer {_apiKey}");
            }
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
            return !string.IsNullOrEmpty(_apiKey);
        }

        public async Task<(bool success, string result)> StructurerNoteAsync(string nomComplet, string noteBrute)
        {
            if (!IsApiKeyConfigured())
            {
                return (false, "Clé API OpenAI non configurée. Définissez la variable d'environnement OPENAI_API_KEY.");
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

                var requestBody = new
                {
                    model = MODEL,
                    messages = new[]
                    {
                        new { role = "system", content = BuildSystemPrompt() },
                        new { role = "user", content = userPrompt }
                    },
                    temperature = 0.2,
                    max_tokens = 1200
                };

                var json = JsonSerializer.Serialize(requestBody);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                var response = await _httpClient.PostAsync(ENDPOINT, content);
                var responseBody = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    return response.StatusCode switch
                    {
                        System.Net.HttpStatusCode.Unauthorized => (false, "Erreur 401: Clé API invalide."),
                        System.Net.HttpStatusCode.TooManyRequests => (false, "Erreur 429: Trop de requêtes. Veuillez réessayer plus tard."),
                        System.Net.HttpStatusCode.InternalServerError => (false, "Erreur 500: Erreur serveur OpenAI."),
                        _ => (false, $"Erreur {(int)response.StatusCode}: {response.ReasonPhrase}")
                    };
                }

                using var document = JsonDocument.Parse(responseBody);
                var root = document.RootElement;
                
                if (root.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0)
                {
                    var messageContent = choices[0]
                        .GetProperty("message")
                        .GetProperty("content")
                        .GetString();
                    
                    return (true, messageContent ?? "Aucun contenu retourné.");
                }

                return (false, "Format de réponse inattendu.");
            }
            catch (HttpRequestException ex)
            {
                return (false, $"Erreur réseau: {ex.Message}");
            }
            catch (JsonException ex)
            {
                return (false, $"Erreur de traitement de la réponse: {ex.Message}");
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
                return (false, "Clé API OpenAI non configurée. Définissez la variable d'environnement OPENAI_API_KEY.");
            }

            if (string.IsNullOrWhiteSpace(question))
            {
                return (false, "La question est requise.");
            }

            try
            {
                // Utiliser le prompt chat spécifique au lieu du système global
                var systemPrompt = customSystemPrompt ?? _promptConfig.GetActivePrompt("chat_interaction");

                // Construire la liste des messages avec historique
                var messagesList = new List<object>
                {
                    new { role = "system", content = systemPrompt }
                };

                // Ajouter l'historique des 3 derniers échanges (max)
                if (historique != null && historique.Count > 0)
                {
                    var recentHistory = historique.TakeLast(3);
                    foreach (var exchange in recentHistory)
                    {
                        messagesList.Add(new { role = "user", content = exchange.Question });
                        messagesList.Add(new { role = "assistant", content = exchange.Response });
                    }
                }

                // Ajouter la question actuelle avec contexte
                var userPrompt = string.IsNullOrWhiteSpace(contexte) 
                    ? $@"QUESTION
-------------------
{question}"
                    : $@"CONTEXTE (extraits)
-------------------
{contexte}

QUESTION
-------------------
{question}";

                messagesList.Add(new { role = "user", content = userPrompt });

                var requestBody = new
                {
                    model = MODEL,
                    messages = messagesList.ToArray(),
                    temperature = 0.3,
                    max_tokens = 1500
                };

                var json = JsonSerializer.Serialize(requestBody);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                var response = await _httpClient.PostAsync(ENDPOINT, content);
                var responseBody = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    return response.StatusCode switch
                    {
                        System.Net.HttpStatusCode.Unauthorized => (false, "Erreur 401: Clé API invalide."),
                        System.Net.HttpStatusCode.TooManyRequests => (false, "Erreur 429: Trop de requêtes. Veuillez réessayer plus tard."),
                        System.Net.HttpStatusCode.InternalServerError => (false, "Erreur 500: Erreur serveur OpenAI."),
                        _ => (false, $"Erreur {(int)response.StatusCode}: {response.ReasonPhrase}")
                    };
                }

                using var document = JsonDocument.Parse(responseBody);
                var root = document.RootElement;
                
                if (root.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0)
                {
                    var messageContent = choices[0]
                        .GetProperty("message")
                        .GetProperty("content")
                        .GetString();
                    
                    return (true, messageContent ?? "Aucun contenu retourné.");
                }

                return (false, "Format de réponse inattendu.");
            }
            catch (HttpRequestException ex)
            {
                return (false, $"Erreur réseau: {ex.Message}");
            }
            catch (JsonException ex)
            {
                return (false, $"Erreur de traitement de la réponse: {ex.Message}");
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
                return (false, "", "Clé API OpenAI non configurée. Définissez la variable d'environnement OPENAI_API_KEY.");
            }

            if (string.IsNullOrWhiteSpace(prompt))
            {
                return (false, "", "Le prompt est requis.");
            }

            try
            {
                var requestBody = new
                {
                    model = MODEL,
                    messages = new[]
                    {
                        new { role = "system", content = "Tu es un assistant IA médical professionnel et précis." },
                        new { role = "user", content = prompt }
                    },
                    temperature = 0.3,
                    max_tokens = maxTokens
                };

                var json = JsonSerializer.Serialize(requestBody);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                var response = await _httpClient.PostAsync(ENDPOINT, content);
                var responseBody = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    var errorMsg = response.StatusCode switch
                    {
                        System.Net.HttpStatusCode.Unauthorized => "Erreur 401: Clé API invalide.",
                        System.Net.HttpStatusCode.TooManyRequests => "Erreur 429: Trop de requêtes. Veuillez réessayer plus tard.",
                        System.Net.HttpStatusCode.InternalServerError => "Erreur 500: Erreur serveur OpenAI.",
                        _ => $"Erreur {(int)response.StatusCode}: {response.ReasonPhrase}"
                    };
                    return (false, "", errorMsg);
                }

                using var document = JsonDocument.Parse(responseBody);
                var root = document.RootElement;
                
                if (root.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0)
                {
                    var messageContent = choices[0]
                        .GetProperty("message")
                        .GetProperty("content")
                        .GetString();
                    
                    return (true, messageContent ?? "", null);
                }

                return (false, "", "Format de réponse inattendu.");
            }
            catch (HttpRequestException ex)
            {
                return (false, "", $"Erreur réseau: {ex.Message}");
            }
            catch (JsonException ex)
            {
                return (false, "", $"Erreur de traitement de la réponse: {ex.Message}");
            }
            catch (Exception ex)
            {
                return (false, "", $"Erreur inattendue: {ex.Message}");
            }
        }
    }
}
