using System;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace MedCompanion
{
    public class OpenAIService
    {
        private const string MODEL = "gpt-4o-mini";
        private const string ENDPOINT = "https://api.openai.com/v1/chat/completions";
        private const string SYSTEM_PROMPT = "Tu es pédopsychiatre.";
        
        private readonly HttpClient _httpClient;
        private readonly string _apiKey;

        public OpenAIService()
        {
            _apiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY") ?? string.Empty;
            _httpClient = new HttpClient();
            
            if (!string.IsNullOrEmpty(_apiKey))
            {
                _httpClient.DefaultRequestHeaders.Add("Authorization", $"Bearer {_apiKey}");
            }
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
                var userPrompt = $@"Patient: {nomComplet}
Tâche: Structure la note suivante en un compte-rendu clinique clair (titres et puces si utile). 
Note brute:
{noteBrute}";

                var requestBody = new
                {
                    model = MODEL,
                    messages = new[]
                    {
                        new { role = "system", content = SYSTEM_PROMPT },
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

        public async Task<(bool success, string result)> ChatAvecContexteAsync(string contexte, string question, string? customSystemPrompt = null)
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
                var systemPrompt = customSystemPrompt ?? @"Tu es pédopsychiatre. Réponds en français naturel, sans inventer.
Appuie-toi sur le contexte fourni ; s'il est insuffisant, dis-le et propose quoi vérifier.
Donne une réponse directe, des hypothèses non exclusives + différentiel bref, des pistes concrètes (feuille de route) et les points de vigilance.";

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

                var requestBody = new
                {
                    model = MODEL,
                    messages = new[]
                    {
                        new { role = "system", content = systemPrompt },
                        new { role = "user", content = userPrompt }
                    },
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
    }
}
