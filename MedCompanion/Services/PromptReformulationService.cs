using System;
using System.Threading.Tasks;

namespace MedCompanion.Services
{
    /// <summary>
    /// Service d'assistance à la reformulation de prompts via IA
    /// </summary>
    public class PromptReformulationService
    {
        private readonly OpenAIService _openAIService;

        public PromptReformulationService(OpenAIService openAIService)
        {
            _openAIService = openAIService;
        }

        /// <summary>
        /// Reformule un prompt selon une demande utilisateur
        /// </summary>
        /// <param name="currentPrompt">Le prompt actuel à améliorer</param>
        /// <param name="userRequest">La demande de modification (ex: "Rends-le plus concis")</param>
        /// <returns>(success, reformulatedPrompt, error)</returns>
        public async Task<(bool success, string reformulatedPrompt, string? error)> ReformulatePromptAsync(
            string currentPrompt, 
            string userRequest)
        {
            if (string.IsNullOrWhiteSpace(currentPrompt))
                return (false, "", "Le prompt actuel est vide");

            if (string.IsNullOrWhiteSpace(userRequest))
                return (false, "", "Veuillez décrire votre demande de modification");

            try
            {
                var systemPrompt = @"Tu es un expert en prompt engineering médical.

Ton rôle : Reformuler des prompts pour un assistant IA médical selon les demandes de l'utilisateur.

RÈGLES IMPORTANTES :
1. Garde la structure générale du prompt
2. Conserve les placeholders {{Variables}} tels quels
3. Améliore selon la demande sans dénaturer l'intention originale
4. Reste dans un ton professionnel médical
5. Retourne UNIQUEMENT le prompt reformulé, sans commentaire ni explication";

                var userPrompt = $@"PROMPT ACTUEL
--------------
{currentPrompt}

DEMANDE DE MODIFICATION
-----------------------
{userRequest}

TÂCHE
-----
Reformule le prompt selon la demande. Retourne UNIQUEMENT le nouveau prompt, sans introduction ni conclusion.";

                var (success, result, error) = await _openAIService.GenerateTextAsync(
                    $"{systemPrompt}\n\n{userPrompt}",
                    maxTokens: 2000
                );

                if (!success)
                    return (false, "", error ?? "Erreur lors de la reformulation");

                return (true, result.Trim(), null);
            }
            catch (Exception ex)
            {
                return (false, "", $"Erreur inattendue: {ex.Message}");
            }
        }
    }
}
