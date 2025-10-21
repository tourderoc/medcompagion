using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace MedCompanion.Services
{
    /// <summary>
    /// Service pour extraire automatiquement un template à partir d'un exemple de courrier
    /// </summary>
    public class TemplateExtractorService
    {
        private readonly OpenAIService _openAIService;

        public TemplateExtractorService(OpenAIService openAIService)
        {
            _openAIService = openAIService;
        }

        /// <summary>
        /// Extrait un template à partir d'un exemple de courrier
        /// </summary>
        public async Task<(bool success, string templateMarkdown, string suggestedName, List<string> variables, string error)> 
            ExtractTemplateFromExample(string exampleLetter)
        {
            if (string.IsNullOrWhiteSpace(exampleLetter))
            {
                return (false, string.Empty, string.Empty, new List<string>(), "Le courrier exemple est vide.");
            }

            try
            {
                var systemPrompt = @"Tu es un expert en analyse de documents médicaux. Ta tâche est d'analyser un exemple de courrier médical et d'en extraire un template réutilisable.

INSTRUCTIONS :
1. Identifie TOUTES les parties variables du courrier (noms, prénoms, dates, âges, diagnostics, établissements, etc.)
2. Remplace chaque partie variable par un placeholder au format {{Nom_Variable}}
3. Conserve EXACTEMENT la structure, mise en forme et ponctuation du courrier original
4. Utilise des noms de variables CLAIRS et DESCRIPTIFS en français
5. Propose un nom court et pertinent pour ce type de courrier

FORMAT DE RÉPONSE ATTENDU :
```TEMPLATE_NAME
[Nom court du template, ex: ""Demande d'évaluation orthophonique""]
```

```TEMPLATE_CONTENT
[Le template avec les placeholders {{Variable}}]
```

```VARIABLES
{{Variable1}}, {{Variable2}}, {{Variable3}}, ...
```

EXEMPLES DE VARIABLES :
- {{Nom_Prenom}} pour un nom complet
- {{Age}} pour l'âge
- {{Date_Naissance}} pour une date de naissance
- {{Ecole}} pour un établissement scolaire
- {{Classe}} pour une classe
- {{Diagnostic}} pour un diagnostic médical
- {{Symptomes}} pour une description de symptômes
- {{Destinataire}} pour le destinataire du courrier";

                var userPrompt = $@"Analyse ce courrier médical et extrait-en un template réutilisable :

{exampleLetter}";

                var (success, result) = await _openAIService.ChatAvecContexteAsync(
                    string.Empty,
                    userPrompt,
                    null,
                    systemPrompt
                );

                if (!success)
                {
                    return (false, string.Empty, string.Empty, new List<string>(), result);
                }

                // Parser la réponse de l'IA
                var (parsedSuccess, templateName, templateContent, variables) = ParseAIResponse(result);

                if (!parsedSuccess)
                {
                    return (false, string.Empty, string.Empty, new List<string>(), 
                        "Impossible d'analyser la réponse de l'IA. Réessayez.");
                }

                return (true, templateContent, templateName, variables, string.Empty);
            }
            catch (Exception ex)
            {
                return (false, string.Empty, string.Empty, new List<string>(), 
                    $"Erreur lors de l'extraction : {ex.Message}");
            }
        }

        /// <summary>
        /// Parse la réponse de l'IA pour extraire le nom, le contenu et les variables
        /// </summary>
        private (bool success, string name, string content, List<string> variables) ParseAIResponse(string aiResponse)
        {
            try
            {
                // Extraire TEMPLATE_NAME
                var nameMatch = Regex.Match(aiResponse, @"```TEMPLATE_NAME\s*\n(.+?)\n```", RegexOptions.Singleline);
                var name = nameMatch.Success ? nameMatch.Groups[1].Value.Trim() : "Template personnalisé";

                // Extraire TEMPLATE_CONTENT
                var contentMatch = Regex.Match(aiResponse, @"```TEMPLATE_CONTENT\s*\n(.+?)\n```", RegexOptions.Singleline);
                if (!contentMatch.Success)
                {
                    return (false, string.Empty, string.Empty, new List<string>());
                }
                var content = contentMatch.Groups[1].Value.Trim();

                // Extraire VARIABLES
                var variablesMatch = Regex.Match(aiResponse, @"```VARIABLES\s*\n(.+?)\n```", RegexOptions.Singleline);
                var variables = new List<string>();
                
                if (variablesMatch.Success)
                {
                    var variablesStr = variablesMatch.Groups[1].Value;
                    variables = variablesStr
                        .Split(new[] { ',', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                        .Select(v => v.Trim().Replace("{{", "").Replace("}}", ""))
                        .Where(v => !string.IsNullOrWhiteSpace(v))
                        .Distinct()
                        .ToList();
                }
                else
                {
                    // Fallback : extraire les variables directement du contenu
                    variables = ExtractVariablesFromContent(content);
                }

                return (true, name, content, variables);
            }
            catch
            {
                return (false, string.Empty, string.Empty, new List<string>());
            }
        }

        /// <summary>
        /// Extrait les variables d'un template en analysant les {{placeholders}}
        /// </summary>
        private List<string> ExtractVariablesFromContent(string templateContent)
        {
            var matches = Regex.Matches(templateContent, @"\{\{([^}]+)\}\}");
            return matches
                .Cast<Match>()
                .Select(m => m.Groups[1].Value.Trim())
                .Distinct()
                .ToList();
        }

        /// <summary>
        /// Valide qu'un template est bien formé
        /// </summary>
        public (bool isValid, string error) ValidateTemplate(string templateMarkdown)
        {
            if (string.IsNullOrWhiteSpace(templateMarkdown))
            {
                return (false, "Le template est vide.");
            }

            // Vérifier que les placeholders sont bien formés
            var invalidPlaceholders = Regex.Matches(templateMarkdown, @"\{[^{]|[^}]\}");
            if (invalidPlaceholders.Count > 0)
            {
                return (false, "Le template contient des accolades mal formées. Utilisez {{Variable}}.");
            }

            // Vérifier qu'il y a au moins une variable
            var variables = ExtractVariablesFromContent(templateMarkdown);
            if (variables.Count == 0)
            {
                return (false, "Le template doit contenir au moins une variable {{Variable}}.");
            }

            return (true, string.Empty);
        }
    }
}
