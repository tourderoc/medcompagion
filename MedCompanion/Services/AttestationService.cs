using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MedCompanion.Models;

namespace MedCompanion.Services
{
    /// <summary>
    /// Service de gestion des attestations médicales
    /// Génération locale sans IA, formulaires simples, export DOCX avec signature
    /// </summary>
    public class AttestationService
    {
        private readonly AppSettings _settings;
        private readonly StorageService _storageService;
        private readonly LetterService _letterService;
        private readonly OpenAIService _openAIService;
        private readonly List<AttestationTemplate> _templates;

        public AttestationService(StorageService storageService, LetterService letterService, OpenAIService openAIService)
        {
            _settings = new AppSettings();
            _storageService = storageService;
            _letterService = letterService;
            _openAIService = openAIService;
            _templates = InitializeTemplates();
        }

        /// <summary>
        /// Initialise les 4 modèles d'attestations de base
        /// </summary>
        private List<AttestationTemplate> InitializeTemplates()
        {
            return new List<AttestationTemplate>
            {
                // 1️⃣ ATTESTATION DE PRÉSENCE
                new AttestationTemplate
                {
                    Type = "Presence",
                    DisplayName = "Attestation de présence",
                    Description = "Atteste que l'enfant a été reçu en consultation ce jour",
                    RequiredFields = new List<string> { "Nom_Prenom", "Date_Naissance" },
                    OptionalFields = new List<string> { "Accompagnateur" },
                    Markdown = @"# Attestation de présence

Je soussigné {{Medecin}}, pédopsychiatre, atteste que **{{Nom_Prenom}}**, né(e) le {{Date_Naissance}}{{Accompagnateur_Text}}, a été reçu(e) en consultation ce jour.

Cette attestation est délivrée pour valoir ce que de droit."
                },

                // 2️⃣ ATTESTATION DE SUIVI
                new AttestationTemplate
                {
                    Type = "Suivi",
                    DisplayName = "Attestation de suivi",
                    Description = "Confirme un suivi pédopsychiatrique en cours",
                    RequiredFields = new List<string> { "Nom_Prenom", "Date_Naissance" },
                    OptionalFields = new List<string> { "Date_Debut_Suivi", "Frequence_Suivi" },
                    Markdown = @"# Attestation de suivi

Je soussigné {{Medecin}}, pédopsychiatre, atteste que **{{Nom_Prenom}}**, né(e) le {{Date_Naissance}}, bénéficie d'un suivi pédopsychiatrique régulier{{Date_Debut_Suivi_Text}}{{Frequence_Suivi_Text}}.

Cette attestation est délivrée pour valoir ce que de droit."
                },

                // 3️⃣ ARRÊT SCOLAIRE
                new AttestationTemplate
                {
                    Type = "Arret",
                    DisplayName = "Arrêt scolaire",
                    Description = "Justifie un repos ou une absence scolaire",
                    RequiredFields = new List<string> { "Nom_Prenom", "Date_Naissance", "Date_Debut", "Date_Fin" },
                    OptionalFields = new List<string> { "Motif_Arret" },
                    Markdown = @"# Arrêt scolaire

Je soussigné {{Medecin}}, pédopsychiatre, atteste que **{{Nom_Prenom}}**, né(e) le {{Date_Naissance}}, nécessite un repos scolaire du **{{Date_Debut}}** au **{{Date_Fin}}**{{Motif_Arret_Text}}.

Cette attestation est délivrée pour valoir ce que de droit."
                },

                // 4️⃣ AMÉNAGEMENTS SCOLAIRES
                new AttestationTemplate
                {
                    Type = "Amenagement",
                    DisplayName = "Aménagements scolaires",
                    Description = "Liste d'adaptations scolaires recommandées",
                    RequiredFields = new List<string> { "Nom_Prenom", "Date_Naissance", "Liste_Amenagements" },
                    OptionalFields = new List<string> { "Duree_Amenagements" },
                    Markdown = @"# Aménagements scolaires recommandés

Je soussigné {{Medecin}}, pédopsychiatre, recommande les aménagements suivants pour **{{Nom_Prenom}}**, né(e) le {{Date_Naissance}} :

{{Liste_Amenagements}}

Ces aménagements visent à favoriser la réussite scolaire et le bien-être de l'enfant{{Duree_Amenagements_Text}}.

Cette attestation est délivrée pour valoir ce que de droit."
                }
            };
        }

        /// <summary>
        /// Récupère tous les types d'attestations disponibles
        /// </summary>
        public List<AttestationTemplate> GetAvailableTemplates()
        {
            return _templates;
        }

        /// <summary>
        /// Récupère un template par son type
        /// </summary>
        public AttestationTemplate? GetTemplate(string type)
        {
            return _templates.FirstOrDefault(t => t.Type.Equals(type, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Détecte les champs manquants pour une attestation donnée
        /// </summary>
        public (List<string> missingRequired, List<string> missingOptional) DetectMissingFields(
            string type,
            PatientMetadata? metadata)
        {
            var template = GetTemplate(type);
            if (template == null)
                return (new List<string>(), new List<string>());

            var missingRequired = new List<string>();
            var missingOptional = new List<string>();

            // Champs toujours disponibles depuis PatientMetadata
            var availableFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            
            if (metadata != null)
            {
                // Construire Nom_Prenom automatiquement si Nom ET Prenom sont disponibles
                if (!string.IsNullOrEmpty(metadata.Nom) && !string.IsNullOrEmpty(metadata.Prenom))
                    availableFields.Add("Nom_Prenom");
                
                if (!string.IsNullOrEmpty(metadata.DobFormatted))
                    availableFields.Add("Date_Naissance");
            }

            // Champs toujours disponibles depuis AppSettings
            availableFields.Add("Medecin");
            availableFields.Add("Ville");
            availableFields.Add("Date_Jour");

            // Vérifier les champs requis
            foreach (var field in template.RequiredFields)
            {
                if (!availableFields.Contains(field))
                {
                    missingRequired.Add(field);
                }
            }

            // Vérifier les champs optionnels
            foreach (var field in template.OptionalFields)
            {
                if (!availableFields.Contains(field))
                {
                    missingOptional.Add(field);
                }
            }

            return (missingRequired, missingOptional);
        }

        /// <summary>
        /// Génère une attestation en remplaçant les placeholders
        /// </summary>
        public (bool success, string markdown, string error) GenerateAttestation(
            string type,
            Dictionary<string, string> userFields,
            PatientMetadata? metadata)
        {
            try
            {
                var template = GetTemplate(type);
                if (template == null)
                    return (false, string.Empty, $"Type d'attestation inconnu : {type}");

                // Fusionner tous les champs disponibles
                var allFields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                // 1. Champs depuis AppSettings (toujours disponibles)
                allFields["Medecin"] = _settings.Medecin;
                allFields["Ville"] = _settings.Ville;
                allFields["Date_Jour"] = DateTime.Now.ToString("dd/MM/yyyy");

                // 2. Champs depuis PatientMetadata
                if (metadata != null)
                {
                    // Construire Nom_Prenom au format "NOM Prénom" (français standard)
                    if (!string.IsNullOrEmpty(metadata.Nom) && !string.IsNullOrEmpty(metadata.Prenom))
                        allFields["Nom_Prenom"] = $"{metadata.Nom.ToUpper()} {metadata.Prenom}";
                    
                    if (!string.IsNullOrEmpty(metadata.DobFormatted))
                        allFields["Date_Naissance"] = metadata.DobFormatted;
                }

                // 3. Champs fournis par l'utilisateur (priorité la plus haute)
                foreach (var kvp in userFields)
                {
                    allFields[kvp.Key] = kvp.Value;
                }

                // Remplacer les placeholders dans le markdown
                var markdown = template.Markdown;
                
                // Traitement spécial pour les champs optionnels avec texte conditionnel
                markdown = ProcessConditionalFields(markdown, allFields);
                
                // Remplacer les placeholders standards
                foreach (var kvp in allFields)
                {
                    var placeholder = $"{{{{{kvp.Key}}}}}";
                    markdown = markdown.Replace(placeholder, kvp.Value);
                }

                // Vérifier qu'il ne reste pas de placeholders non remplacés
                var remainingPlaceholders = Regex.Matches(markdown, @"\{\{([^}]+)\}\}");
                if (remainingPlaceholders.Count > 0)
                {
                    var missing = string.Join(", ", remainingPlaceholders.Cast<Match>()
                        .Select(m => m.Groups[1].Value));
                    return (false, string.Empty, $"Champs manquants : {missing}");
                }

                // Contrôles qualité
                var (isValid, validationError) = ValidateAttestation(markdown, template);
                if (!isValid)
                    return (false, string.Empty, validationError);

                return (true, markdown, string.Empty);
            }
            catch (Exception ex)
            {
                return (false, string.Empty, $"Erreur lors de la génération : {ex.Message}");
            }
        }

        /// <summary>
        /// Traite les champs conditionnels (ex: "{{Date_Debut_Suivi_Text}}")
        /// </summary>
        private string ProcessConditionalFields(string markdown, Dictionary<string, string> fields)
        {
            // Pattern pour détecter les champs conditionnels (suffixe _Text)
            var conditionalPattern = @"\{\{(\w+)_Text\}\}";
            var matches = Regex.Matches(markdown, conditionalPattern);

            foreach (Match match in matches)
            {
                var baseFieldName = match.Groups[1].Value;
                var placeholder = match.Value;

                // Vérifier si le champ de base existe
                if (fields.ContainsKey(baseFieldName) && !string.IsNullOrWhiteSpace(fields[baseFieldName]))
                {
                    // Générer le texte conditionnel selon le champ
                    string conditionalText = baseFieldName switch
                    {
                        "Date_Debut_Suivi" => $" depuis le {fields[baseFieldName]}",
                        "Frequence_Suivi" => $" ({fields[baseFieldName]})",
                        "Motif_Arret" => $" ({fields[baseFieldName]})",
                        "Duree_Amenagements" => $" pour une durée de {fields[baseFieldName]}",
                        "Accompagnateur" => $", accompagné(e) de {fields[baseFieldName]}",
                        _ => string.Empty
                    };

                    markdown = markdown.Replace(placeholder, conditionalText);
                }
                else
                {
                    // Champ absent ou vide → Supprimer le placeholder
                    markdown = markdown.Replace(placeholder, string.Empty);
                }
            }

            return markdown;
        }

        /// <summary>
        /// Valide une attestation (longueur, mots interdits)
        /// </summary>
        private (bool isValid, string error) ValidateAttestation(string markdown, AttestationTemplate template)
        {
            // Vérifier la longueur
            if (markdown.Length > template.MaxLength)
            {
                return (false, $"L'attestation dépasse la longueur maximale autorisée ({template.MaxLength} caractères)");
            }

            // Vérifier les mots interdits
            var lowerMarkdown = markdown.ToLower();
            foreach (var forbiddenWord in template.ForbiddenWords)
            {
                if (lowerMarkdown.Contains(forbiddenWord.ToLower()))
                {
                    return (false, $"Mot interdit détecté : '{forbiddenWord}'. Les attestations ne doivent contenir aucune mention médicale sensible.");
                }
            }

            return (true, string.Empty);
        }

        /// <summary>
        /// Sauvegarde une attestation et exporte en DOCX avec signature
        /// </summary>
        public (bool success, string message, string mdPath, string docxPath) SaveAndExportAttestation(
            string nomComplet,
            string type,
            string markdown)
        {
            try
            {
                // Créer le dossier attestations DANS le dossier patient
                var patientDir = _storageService.GetPatientDirectory(nomComplet);
                var attestationsDir = Path.Combine(patientDir, "attestations");
                Directory.CreateDirectory(attestationsDir);

                // Générer le nom de fichier
                var now = DateTime.Now;
                var typeSlug = type.ToLower().Replace(" ", "_");
                var fileName = $"{now:yyyy-MM-dd_HHmm}_{typeSlug}.md";
                var mdPath = Path.Combine(attestationsDir, fileName);

                // Gérer les doublons
                int version = 2;
                while (File.Exists(mdPath))
                {
                    fileName = $"{now:yyyy-MM-dd_HHmm}_{typeSlug}_v{version}.md";
                    mdPath = Path.Combine(attestationsDir, fileName);
                    version++;
                }

                // Sauvegarder le markdown
                var content = new StringBuilder();
                content.AppendLine("---");
                content.AppendLine($"patient: \"{nomComplet}\"");
                content.AppendLine($"type: \"attestation_{type}\"");
                content.AppendLine($"date: \"{now:yyyy-MM-ddTHH:mm}\"");
                content.AppendLine("---");
                content.AppendLine();
                content.Append(markdown);

                File.WriteAllText(mdPath, content.ToString(), Encoding.UTF8);

                // Exporter en DOCX avec signature numérique
                var (exportSuccess, exportMessage, docxPath) = _letterService.ExportToDocx(
                    nomComplet,
                    markdown,
                    mdPath
                );

                if (exportSuccess)
                {
                    return (true, $"✅ Attestation sauvegardée et exportée (.md + .docx)", mdPath, docxPath);
                }
                else
                {
                    return (false, $"⚠️ Attestation sauvegardée (.md) mais erreur export DOCX : {exportMessage}", mdPath, string.Empty);
                }
            }
            catch (Exception ex)
            {
                return (false, $"❌ Erreur lors de la sauvegarde : {ex.Message}", string.Empty, string.Empty);
            }
        }

        /// <summary>
        /// Génère une attestation personnalisée avec l'IA à partir d'une consigne
        /// </summary>
        public async System.Threading.Tasks.Task<(bool success, string markdown, string error)> GenerateCustomAttestationAsync(
            string consigne,
            PatientMetadata? metadata)
        {
            try
            {
                // Construire le contexte patient
                var contextBuilder = new StringBuilder();
                contextBuilder.AppendLine("INFORMATIONS PATIENT");
                contextBuilder.AppendLine("----");
                
                if (metadata != null)
                {
                    if (!string.IsNullOrEmpty(metadata.Nom) && !string.IsNullOrEmpty(metadata.Prenom))
                        contextBuilder.AppendLine($"- Nom complet : {metadata.Nom.ToUpper()} {metadata.Prenom}");
                    
                    if (metadata.Age.HasValue)
                        contextBuilder.AppendLine($"- Âge : {metadata.Age} ans");
                    
                    if (!string.IsNullOrEmpty(metadata.DobFormatted))
                        contextBuilder.AppendLine($"- Date de naissance : {metadata.DobFormatted}");
                    
                    if (!string.IsNullOrEmpty(metadata.Sexe))
                        contextBuilder.AppendLine($"- Sexe : {metadata.Sexe}");
                }
                
                contextBuilder.AppendLine();

                var systemPrompt = $@"Tu es l'assistant du {_settings.Medecin}, pédopsychiatre.
Tu génères des attestations médicales SIMPLES et COURTES.

RÈGLES ABSOLUES :
- Format : Markdown avec titre (# Titre) et corps
- Ton : professionnel, factuel, neutre
- Longueur : MAXIMUM 5-6 lignes de corps
- Structure standard : ""Je soussigné {{{{Medecin}}}}, pédopsychiatre, atteste que...""
- Terminer TOUJOURS par : ""Cette attestation est délivrée pour valoir ce que de droit.""
- NE PAS inclure en-tête, date, signature (ajoutés automatiquement)
- NE JAMAIS utiliser les vrais noms/dates - UTILISER UNIQUEMENT les placeholders
- PAS de mentions médicales sensibles (diagnostic précis, traitement, etc.)

⚠️ PLACEHOLDERS OBLIGATOIRES ⚠️
Tu dois IMPÉRATIVEMENT utiliser ces placeholders EXACTS (avec accolades doubles) :
- {{{{Medecin}}}} pour le nom du médecin
- {{{{Nom_Prenom}}}} pour le nom et prénom du patient
- {{{{Date_Naissance}}}} pour la date de naissance

❌ N'ÉCRIS JAMAIS de vrais noms comme ""DUPONT Jean"" ou ""Dr Martin""
✅ UTILISE TOUJOURS {{{{Nom_Prenom}}}} à la place";

                var userPrompt = $@"{contextBuilder}
DEMANDE DE L'UTILISATEUR
----
{consigne}

CONSIGNES DE GÉNÉRATION
----
Génère une attestation SIMPLE et COURTE (5-6 lignes maximum) selon la demande.

⚠️ FORMAT OBLIGATOIRE (copie exactement cette structure) :

# [Titre de l'attestation selon la demande]

Je soussigné {{{{Medecin}}}}, pédopsychiatre, atteste que **{{{{Nom_Prenom}}}}**, né(e) le {{{{Date_Naissance}}}}, [contenu adapté à la demande].

Cette attestation est délivrée pour valoir ce que de droit.

EXEMPLES CORRECTS :

Exemple 1 (aptitude piscine) :
# Attestation d'aptitude à la pratique de la natation

Je soussigné {{{{Medecin}}}}, pédopsychiatre, atteste que **{{{{Nom_Prenom}}}}**, né(e) le {{{{Date_Naissance}}}}, est apte à pratiquer la natation.

Cette attestation est délivrée pour valoir ce que de droit.

Exemple 2 (contre-indication sport) :
# Contre-indication temporaire aux activités sportives collectives

Je soussigné {{{{Medecin}}}}, pédopsychiatre, atteste que **{{{{Nom_Prenom}}}}**, né(e) le {{{{Date_Naissance}}}}, présente une contre-indication temporaire aux activités sportives en collectivité.

Cette attestation est délivrée pour valoir ce que de droit.

⚠️ RAPPEL CRITIQUE :
- Utilise EXACTEMENT {{{{Nom_Prenom}}}} (pas de vrai nom)
- Utilise EXACTEMENT {{{{Date_Naissance}}}} (pas de vraie date)  
- Utilise EXACTEMENT {{{{Medecin}}}} (pas de vrai nom de médecin)
- Les accolades doubles sont OBLIGATOIRES : {{{{ }}}}";

                var (success, result) = await _openAIService.ChatAvecContexteAsync(
                    string.Empty,
                    userPrompt,
                    null,
                    systemPrompt
                );

                if (!success)
                {
                    return (false, string.Empty, $"Erreur IA : {result}");
                }

                // Nettoyer le résultat
                var markdown = result.Trim();
                if (markdown.StartsWith("```markdown"))
                    markdown = markdown.Substring(11);
                if (markdown.StartsWith("```"))
                    markdown = markdown.Substring(3);
                if (markdown.EndsWith("```"))
                    markdown = markdown.Substring(0, markdown.Length - 3);
                markdown = markdown.Trim();

                // Vérifier que les placeholders sont présents
                if (!markdown.Contains("{{Nom_Prenom}}") || !markdown.Contains("{{Date_Naissance}}"))
                {
                    return (false, string.Empty, "L'IA n'a pas généré les placeholders requis. Réessayez.");
                }

                return (true, markdown, string.Empty);
            }
            catch (Exception ex)
            {
                return (false, string.Empty, $"Erreur : {ex.Message}");
            }
        }

        /// <summary>
        /// Récupère la liste des attestations d'un patient
        /// </summary>
        public List<(DateTime date, string type, string preview, string mdPath, string docxPath)> GetAttestations(string nomComplet)
        {
            var result = new List<(DateTime, string, string, string, string)>();

            try
            {
                var patientDir = _storageService.GetPatientDirectory(nomComplet);
                var attestationsDir = Path.Combine(patientDir, "attestations");

                if (!Directory.Exists(attestationsDir))
                    return result;

                var mdFiles = Directory.GetFiles(attestationsDir, "*.md", SearchOption.TopDirectoryOnly);

                foreach (var mdFile in mdFiles)
                {
                    var docxFile = Path.ChangeExtension(mdFile, ".docx");
                    var date = File.GetLastWriteTime(mdFile);
                    
                    // Extraire le type depuis le nom de fichier
                    var fileName = Path.GetFileNameWithoutExtension(mdFile);
                    var parts = fileName.Split('_');
                    var type = parts.Length > 2 ? parts[2] : "attestation";
                    
                    // Lire le contenu pour générer un aperçu
                    var content = File.ReadAllText(mdFile);
                    var lines = content.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                    var preview = lines.FirstOrDefault(l => !l.StartsWith("---") && !l.StartsWith("#") && l.Length > 10)
                        ?? "Attestation";
                    
                    if (preview.Length > 50)
                        preview = preview.Substring(0, 47) + "...";

                    result.Add((date, type, preview, mdFile, docxFile));
                }

                return result.OrderByDescending(r => r.Item1).ToList();
            }
            catch
            {
                return result;
            }
        }
    }
}
