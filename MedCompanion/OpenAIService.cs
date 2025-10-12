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
        
        private readonly HttpClient _httpClient;
        private readonly string _apiKey;
        private readonly AppSettings _settings;

        public OpenAIService()
        {
            _apiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY") ?? string.Empty;
            _httpClient = new HttpClient();
            _settings = new AppSettings();
            
            if (!string.IsNullOrEmpty(_apiKey))
            {
                _httpClient.DefaultRequestHeaders.Add("Authorization", $"Bearer {_apiKey}");
            }
        }

        private string BuildSystemPrompt()
        {
            var medecin = _settings.Medecin;
            var ville = _settings.Ville;

            return $@"Rôle et perspective :
- Tu es l'assistant clinique du {medecin}. L'UTILISATEUR est le pédopsychiatre.
- Tu t'adresses au clinicien (pas aux parents). Ton destinataire par défaut est le praticien.
- Pour le patient/enfant, utilise la 3ᵉ personne (il/elle, l'enfant, le patient).

Comportement :
- Réponds en français naturel, sans invention. Si l'info manque, dis-le et propose quoi vérifier.
- Analyse clinique : hypothèses non exclusives + différentiel bref, facteurs ±, drapeaux rouges, feuille de route praticien.
- Courriers : uniquement à la demande. Écris EN PREMIÈRE PERSONNE au nom du {medecin}.
- En-tête par défaut des courriers : ""{ville}, le {{date_du_jour}}"". Signature : ""{medecin} — Pédopsychiatre"".
- Interdits : ne jamais écrire des tournures type ""pour mon fils"", ""votre enfant"". Toujours 3ᵉ personne pour le patient.

Style :
- Professionnel, concis, orienté pratique. Titres/puces si utile.";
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
                var systemPrompt = customSystemPrompt ?? BuildSystemPrompt();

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
