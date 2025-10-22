using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using MedCompanion.Models;

namespace MedCompanion.Services
{
    public class FormulaireAssistantService
    {
        private readonly OpenAIService _openAIService;
        private readonly string _patientsBasePath;

        public FormulaireAssistantService(OpenAIService openAIService)
        {
            _openAIService = openAIService;
            _patientsBasePath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "MedCompanion",
                "patients"
            );
        }

        public async Task<string> GeneratePathologieSection(PatientMetadata patient)
        {
            var context = await LoadPatientContext(patient);
            
            var prompt = @"Génère le contenu pour la section ""PATHOLOGIE MOTIVANT LA DEMANDE"" du CERFA 15695*01.

FORMAT ATTENDU (à remplir):
Pathologie motivant la demande : [Diagnostic principal avec code CIM-10]

Autres pathologies éventuelles : [Comorbidités si pertinentes]

Éléments essentiels à retenir (diagnostic, facteurs de gravité...) : 
[Description concise des éléments clés et facteurs de gravité]

INSTRUCTIONS:
- Utilise les codes CIM-10 appropriés
- Sois concis et factuel
- Mentionne uniquement les pathologies significatives
- Reste dans le format médical professionnel
- Maximum 300 mots";

            var (success, result) = await _openAIService.ChatAvecContexteAsync(context, prompt);
            return success ? result : $"Erreur: {result}";
        }

        public async Task<string> GenerateHistoirePathologieSection(PatientMetadata patient)
        {
            var context = await LoadPatientContext(patient);
            
            var prompt = @"Génère le contenu pour la section ""HISTOIRE DE LA PATHOLOGIE"" du CERFA 15695*01.

FORMAT ATTENDU (à remplir):
Origine, circonstances d'apparition : 
[Description de l'origine et circonstances]

Retard dans les acquisitions (développement psychomoteur, langage...) :
[Pour un enfant, décrire les retards observés]

Antécédents médicaux, chirurgicaux, périnataux en rapport avec le handicap :
[Antécédents pertinents]

INSTRUCTIONS:
- Chronologie claire
- Factuel et précis
- Mention des étapes clés du développement si pertinent
- Maximum 250 mots";

            var (success, result) = await _openAIService.ChatAvecContexteAsync(context, prompt);
            return success ? result : $"Erreur: {result}";
        }

        public async Task<string> GenerateDescriptionCliniqueSection(PatientMetadata patient)
        {
            var context = await LoadPatientContext(patient);
            
            var prompt = @"Génère le contenu pour la section ""DESCRIPTION CLINIQUE ACTUELLE"" du CERFA 15695*01.

FORMAT ATTENDU (à remplir):
Description des signes cliniques invalidants et fréquence :
[Description détaillée des symptômes actuels avec leur fréquence: réguliers >15j/mois, ponctuels <15j/mois, ou permanents]

Perspective d'évolution globale :
[Stabilité / Amélioration / Aggravation / Évolutivité majeure / Incapacité fluctuante]

INSTRUCTIONS:
- Description factuelle des signes cliniques
- Préciser la fréquence et l'intensité
- Mentionner l'impact fonctionnel
- Être réaliste sur le pronostic
- Maximum 300 mots";

            var (success, result) = await _openAIService.ChatAvecContexteAsync(context, prompt);
            return success ? result : $"Erreur: {result}";
        }

        public async Task<string> GenerateTraitementsSection(PatientMetadata patient)
        {
            var context = await LoadPatientContext(patient);
            
            var prompt = @"Génère le contenu pour la section ""TRAITEMENTS ET PRISES EN CHARGE THÉRAPEUTIQUES"" du CERFA 15695*01.

FORMAT ATTENDU (à remplir):
Classes thérapeutiques ou nom des médicaments :
[Médicaments avec posologie si connue]

Effets secondaires du traitement :
[Effets secondaires significatifs]

Suivis pluridisciplinaires réguliers :
[Liste des suivis: Ergothérapeute, Orthophoniste, Psychologue, etc. avec fréquence]

Autre prise en charge concernant les soins :
[CMPP, CMP, CATTP, Hôpital de jour, etc.]

INSTRUCTIONS:
- Lister tous les traitements actuels
- Mentionner effets secondaires impactant la vie quotidienne
- Préciser fréquence des suivis
- Maximum 300 mots";

            var (success, result) = await _openAIService.ChatAvecContexteAsync(context, prompt);
            return success ? result : $"Erreur: {result}";
        }

        public async Task<string> GenerateRetentissementMobiliteSection(PatientMetadata patient)
        {
            var context = await LoadPatientContext(patient);
            
            var prompt = @"Génère le contenu pour la section ""RETENTISSEMENT FONCTIONNEL - MOBILITÉ"" du CERFA 15695*01.

Évalue et décris les capacités de :
- Marcher (seul, avec aide, distance)
- Se déplacer à l'intérieur
- Se déplacer à l'extérieur
- Préhension et motricité fine
- Besoin d'accompagnement

INSTRUCTIONS:
- Factuel sur les capacités réelles
- Mentionne les aides techniques si utilisées
- Précise si besoin d'aide humaine
- Maximum 200 mots";

            var (success, result) = await _openAIService.ChatAvecContexteAsync(context, prompt);
            return success ? result : $"Erreur: {result}";
        }

        public async Task<string> GenerateRetentissementCommunicationSection(PatientMetadata patient)
        {
            var context = await LoadPatientContext(patient);
            
            var prompt = @"Génère le contenu pour la section ""RETENTISSEMENT FONCTIONNEL - COMMUNICATION"" du CERFA 15695*01.

Décris les capacités de :
- S'exprimer et se faire comprendre
- Comprendre les autres
- Utiliser le téléphone
- Utiliser ordinateur/moyens de communication

Mentionne si besoin d'aide humaine (interprète, interface, etc.)

INSTRUCTIONS:
- Description factuelle des capacités
- Mentionner troubles du langage si présents
- Préciser adaptations nécessaires
- Maximum 200 mots";

            var (success, result) = await _openAIService.ChatAvecContexteAsync(context, prompt);
            return success ? result : $"Erreur: {result}";
        }

        public async Task<string> GenerateRetentissementCognitionSection(PatientMetadata patient)
        {
            var context = await LoadPatientContext(patient);
            
            var prompt = @"Génère le contenu pour la section ""RETENTISSEMENT FONCTIONNEL - COGNITION"" du CERFA 15695*01.

Évalue :
- Attention et concentration
- Mémoire (court et long terme)
- Raisonnement et résolution de problèmes
- Orientation dans le temps et l'espace
- Gestion de la sécurité personnelle
- Maîtrise du comportement
- Capacités lecture/écriture/calcul

INSTRUCTIONS:
- Description précise des atteintes cognitives
- Impact sur la vie quotidienne
- Comparaison avec âge développemental attendu
- Maximum 250 mots";

            var (success, result) = await _openAIService.ChatAvecContexteAsync(context, prompt);
            return success ? result : $"Erreur: {result}";
        }

        public async Task<string> GenerateRetentissementAutonomieSection(PatientMetadata patient)
        {
            var context = await LoadPatientContext(patient);
            
            var prompt = @"Génère le contenu pour la section ""RETENTISSEMENT FONCTIONNEL - ENTRETIEN PERSONNEL"" du CERFA 15695*01.

Évalue les capacités de :
- Faire sa toilette
- S'habiller/se déshabiller
- Manger et boire
- Hygiène de l'élimination (urinaire et fécale)
- Continence

Précise si supervision ou aide humaine nécessaire.

INSTRUCTIONS:
- Factuel sur niveau d'autonomie
- Mentionner type d'aide nécessaire
- Maximum 200 mots";

            var (success, result) = await _openAIService.ChatAvecContexteAsync(context, prompt);
            return success ? result : $"Erreur: {result}";
        }

        public async Task<string> GenerateRetentissementVieQuotidienneSection(PatientMetadata patient)
        {
            var context = await LoadPatientContext(patient);
            
            var prompt = @"Génère le contenu pour la section ""RETENTISSEMENT FONCTIONNEL - VIE QUOTIDIENNE ET DOMESTIQUE"" du CERFA 15695*01.

Évalue les capacités de :
- Préparer un repas
- Faire les courses
- Assurer les tâches ménagères
- Gérer son budget
- Prendre son traitement médical
- Gérer son suivi de soins
- Faire des démarches administratives

INSTRUCTIONS:
- Évaluation réaliste par rapport à l'âge
- Mentionner besoin de supervision si nécessaire
- Maximum 200 mots";

            var (success, result) = await _openAIService.ChatAvecContexteAsync(context, prompt);
            return success ? result : $"Erreur: {result}";
        }

        public async Task<string> GenerateRetentissementSocialScolaireSection(PatientMetadata patient)
        {
            var context = await LoadPatientContext(patient);
            
            var prompt = @"Génère le contenu pour la section ""RETENTISSEMENT SUR VIE SOCIALE, SCOLAIRE ET EMPLOI"" du CERFA 15695*01.

Décris l'impact sur :
- Scolarité et études (si applicable)
- Vie sociale et relations avec pairs
- Vie familiale
- Emploi ou recherche d'emploi (si adulte)

Mentionne :
- Aménagements scolaires nécessaires
- Besoin d'accompagnement
- Isolement social éventuel

INSTRUCTIONS:
- Description concrète du retentissement
- Mentionner adaptations nécessaires
- Maximum 250 mots";

            var (success, result) = await _openAIService.ChatAvecContexteAsync(context, prompt);
            return success ? result : $"Erreur: {result}";
        }

        public async Task<string> GenerateRemarquesComplementairesSection(PatientMetadata patient)
        {
            var context = await LoadPatientContext(patient);
            
            var prompt = @"Génère le contenu pour la section ""REMARQUES OU OBSERVATIONS COMPLÉMENTAIRES"" du CERFA 15695*01.

Inclus :
- Éléments importants non couverts dans les autres sections
- Synthèse des besoins principaux
- Particularités de la situation
- Urgence ou priorité de certains besoins

INSTRUCTIONS:
- Synthèse concise mais complète
- Mettre en avant les besoins essentiels
- Rester factuel et professionnel
- Maximum 250 mots";

            var (success, result) = await _openAIService.ChatAvecContexteAsync(context, prompt);
            return success ? result : $"Erreur: {result}";
        }

        private async Task<string> LoadPatientContext(PatientMetadata patient)
        {
            var patientFolder = Path.Combine(_patientsBasePath, $"{patient.Nom}_{patient.Prenom}");
            var contextParts = new List<string>();

            // Informations de base
            contextParts.Add($"Patient: {patient.Prenom} {patient.Nom}");
            
            if (!string.IsNullOrEmpty(patient.Dob) && DateTime.TryParse(patient.Dob, out var dob))
            {
                contextParts.Add($"Date de naissance: {dob:dd/MM/yyyy}");
            }
            
            if (patient.Age.HasValue)
            {
                contextParts.Add($"Âge: {patient.Age} ans");
            }
            
            if (!string.IsNullOrEmpty(patient.Sexe))
            {
                contextParts.Add($"Sexe: {patient.Sexe}");
            }
            
            contextParts.Add("");

            // Charger les notes si disponibles
            var notesPath = Path.Combine(patientFolder, "notes.json");
            if (File.Exists(notesPath))
            {
                try
                {
                    var notesJson = await File.ReadAllTextAsync(notesPath);
                    var notes = JsonSerializer.Deserialize<List<Dictionary<string, object>>>(notesJson);
                    
                    if (notes != null && notes.Any())
                    {
                        contextParts.Add("NOTES CLINIQUES:");
                        var recentNotes = notes.OrderByDescending(n => n.ContainsKey("date") ? n["date"] : "").Take(5);
                        foreach (var note in recentNotes)
                        {
                            if (note.ContainsKey("structured") && note["structured"] != null)
                            {
                                contextParts.Add(note["structured"].ToString());
                                contextParts.Add("");
                            }
                            else if (note.ContainsKey("raw") && note["raw"] != null)
                            {
                                contextParts.Add(note["raw"].ToString());
                                contextParts.Add("");
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Erreur lecture notes: {ex.Message}");
                }
            }

            // Charger les échanges IA si disponibles
            var exchangesPath = Path.Combine(patientFolder, "chat-exchanges.json");
            if (File.Exists(exchangesPath))
            {
                try
                {
                    var exchangesJson = await File.ReadAllTextAsync(exchangesPath);
                    var exchanges = JsonSerializer.Deserialize<List<ChatExchange>>(exchangesJson);
                    
                    if (exchanges != null && exchanges.Any())
                    {
                        contextParts.Add("ÉCHANGES IA RÉCENTS:");
                        var recentExchanges = exchanges.OrderByDescending(e => e.Timestamp).Take(3);
                        foreach (var exchange in recentExchanges)
                        {
                            contextParts.Add($"Question: {exchange.Question}");
                            contextParts.Add($"Réponse: {exchange.Response}");
                            contextParts.Add("");
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Erreur lecture échanges: {ex.Message}");
                }
            }

            return string.Join("\n", contextParts);
        }

        public async Task<Dictionary<string, string>> GenerateAllSections(PatientMetadata patient)
        {
            var sections = new Dictionary<string, string>();

            try
            {
                sections["pathologie"] = await GeneratePathologieSection(patient);
                sections["histoire"] = await GenerateHistoirePathologieSection(patient);
                sections["clinique"] = await GenerateDescriptionCliniqueSection(patient);
                sections["traitements"] = await GenerateTraitementsSection(patient);
                sections["mobilite"] = await GenerateRetentissementMobiliteSection(patient);
                sections["communication"] = await GenerateRetentissementCommunicationSection(patient);
                sections["cognition"] = await GenerateRetentissementCognitionSection(patient);
                sections["autonomie"] = await GenerateRetentissementAutonomieSection(patient);
                sections["vieQuotidienne"] = await GenerateRetentissementVieQuotidienneSection(patient);
                sections["socialScolaire"] = await GenerateRetentissementSocialScolaireSection(patient);
                sections["remarques"] = await GenerateRemarquesComplementairesSection(patient);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Erreur génération sections: {ex.Message}");
            }

            return sections;
        }
    }
}
