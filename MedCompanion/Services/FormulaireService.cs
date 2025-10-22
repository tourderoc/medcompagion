using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using MedCompanion.Models;
using PdfPigDocument = UglyToad.PdfPig.PdfDocument;
using UglyToad.PdfPig.AcroForms;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using PdfSharp.Drawing;

namespace MedCompanion.Services
{
    /// <summary>
    /// Service de gestion des formulaires PDF (MDPH, PAI, etc.)
    /// </summary>
    public class FormulaireService
    {
        private readonly string _configPath;
        private readonly string _baseAssetsPath;
        private List<FormulaireTemplate> _templates = new();

        public FormulaireService()
        {
            _configPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "formulaires-config.json");
            _baseAssetsPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Formulaires");
            
            // Créer le dossier si nécessaire
            if (!Directory.Exists(_baseAssetsPath))
            {
                Directory.CreateDirectory(_baseAssetsPath);
            }
        }

        /// <summary>
        /// Charge les templates de formulaires depuis le fichier de configuration
        /// </summary>
        public async Task LoadTemplatesAsync()
        {
            try
            {
                // Si le fichier de config n'existe pas, créer une config par défaut
                if (!File.Exists(_configPath))
                {
                    await CreateDefaultConfigAsync();
                }

                var json = await File.ReadAllTextAsync(_configPath);
                var config = JsonSerializer.Deserialize<FormulairesConfig>(json);
                
                if (config?.Formulaires != null)
                {
                    _templates = config.Formulaires;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Erreur lors du chargement des templates: {ex.Message}");
                _templates = new List<FormulaireTemplate>();
            }
        }

        /// <summary>
        /// Crée un fichier de configuration par défaut
        /// </summary>
        private async Task CreateDefaultConfigAsync()
        {
            var config = new FormulairesConfig
            {
                Formulaires = new List<FormulaireTemplate>
                {
                    new FormulaireTemplate
                    {
                        Id = "MDPH",
                        Nom = "Dossier MDPH",
                        PdfPath = "Assets/Formulaires/Dossier MDPH.pdf",
                        Description = "Formulaire de demande MDPH",
                        IsActive = true,
                        FieldsMapping = new Dictionary<string, string>()
                    },
                    new FormulaireTemplate
                    {
                        Id = "PAI",
                        Nom = "PAI (Projet d'Accueil Individualisé)",
                        PdfPath = "Assets/Formulaires/Dossier PAI.pdf",
                        Description = "Projet d'Accueil Individualisé",
                        IsActive = true,
                        FieldsMapping = new Dictionary<string, string>()
                    }
                }
            };

            var options = new JsonSerializerOptions 
            { 
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            };
            
            var json = JsonSerializer.Serialize(config, options);
            await File.WriteAllTextAsync(_configPath, json);
        }

        /// <summary>
        /// Récupère tous les templates de formulaires
        /// </summary>
        public List<FormulaireTemplate> GetAllTemplates()
        {
            return _templates.Where(t => t.IsActive).ToList();
        }

        /// <summary>
        /// Récupère un template par son ID
        /// </summary>
        public FormulaireTemplate? GetTemplateById(string id)
        {
            return _templates.FirstOrDefault(t => t.Id == id);
        }

        /// <summary>
        /// Vérifie si le PDF du formulaire existe
        /// </summary>
        public bool PdfExists(string formulaireId)
        {
            var template = GetTemplateById(formulaireId);
            if (template == null) return false;

            var fullPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, template.PdfPath);
            return File.Exists(fullPath);
        }

        /// <summary>
        /// Récupère le chemin complet vers le PDF vierge
        /// </summary>
        public string GetPdfPath(string formulaireId)
        {
            var template = GetTemplateById(formulaireId);
            if (template == null) return string.Empty;

            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, template.PdfPath);
        }

        /// <summary>
        /// Incrémente le compteur d'utilisation d'un formulaire
        /// </summary>
        public async Task IncrementUsageAsync(string formulaireId)
        {
            var template = GetTemplateById(formulaireId);
            if (template == null) return;

            template.UsageCount++;
            template.LastUsedDate = DateTime.Now;

            await SaveConfigAsync();
        }

        /// <summary>
        /// Sauvegarde la configuration
        /// </summary>
        private async Task SaveConfigAsync()
        {
            try
            {
                var config = new FormulairesConfig { Formulaires = _templates };
                var options = new JsonSerializerOptions 
                { 
                    WriteIndented = true,
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                };
                
                var json = JsonSerializer.Serialize(config, options);
                await File.WriteAllTextAsync(_configPath, json);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Erreur lors de la sauvegarde de la config: {ex.Message}");
            }
        }

        /// <summary>
        /// Crée le dossier formulaires pour un patient
        /// </summary>
        public string GetOrCreatePatientFormulairesFolder(string patientId)
        {
            var basePath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "MedCompanion",
                "patients",
                patientId,
                "formulaires"
            );

            if (!Directory.Exists(basePath))
            {
                Directory.CreateDirectory(basePath);
            }

            return basePath;
        }

        /// <summary>
        /// Liste les formulaires remplis d'un patient
        /// </summary>
        public List<FormulaireRempli> GetPatientFormulaires(string patientId)
        {
            var formulaires = new List<FormulaireRempli>();
            var folderPath = GetOrCreatePatientFormulairesFolder(patientId);

            try
            {
                var jsonFiles = Directory.GetFiles(folderPath, "*.json");
                
                foreach (var jsonFile in jsonFiles)
                {
                    var json = File.ReadAllText(jsonFile);
                    var formulaire = JsonSerializer.Deserialize<FormulaireRempli>(json);
                    if (formulaire != null)
                    {
                        formulaires.Add(formulaire);
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Erreur lors du chargement des formulaires patient: {ex.Message}");
            }

            return formulaires.OrderByDescending(f => f.DateCreation).ToList();
        }

        /// <summary>
        /// Extrait les champs d'un formulaire PDF
        /// </summary>
        public List<string> ExtractPdfFields(string pdfPath)
        {
            var fields = new List<string>();
            
            try
            {
                if (!File.Exists(pdfPath))
                {
                    Console.WriteLine($"PDF introuvable: {pdfPath}");
                    return fields;
                }
                
                using (var document = PdfPigDocument.Open(pdfPath))
                {
                    if (document.TryGetForm(out var form))
                    {
                        // Pour l'instant, on retourne juste un compteur
                        // L'API de PdfPig ne rend pas facilement accessible les noms de champs
                        for (int i = 0; i < form.Fields.Count; i++)
                        {
                            fields.Add($"Champ_{i + 1}");
                        }
                    }
                    else
                    {
                        Console.WriteLine("Aucun formulaire AcroForm détecté dans le PDF");
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Erreur extraction champs PDF: {ex.Message}");
            }
            
            return fields;
        }
        
        /// <summary>
        /// Récupère les informations d'un formulaire PDF (nombre de pages, champs, etc.)
        /// </summary>
        public (int pageCount, int fieldCount, List<string> fieldNames, bool hasForm) GetPdfInfo(string formulaireId)
        {
            var pdfPath = GetPdfPath(formulaireId);
            
            if (string.IsNullOrEmpty(pdfPath) || !File.Exists(pdfPath))
            {
                return (0, 0, new List<string>(), false);
            }
            
            try
            {
                using (var document = PdfPigDocument.Open(pdfPath))
                {
                    var pageCount = document.NumberOfPages;
                    var hasForm = document.TryGetForm(out var form);
                    var fieldNames = new List<string>();
                    var fieldCount = 0;
                    
                    if (hasForm && form != null)
                    {
                        // Compter les champs du formulaire
                        fieldCount = form.Fields.Count;
                        
                        // Générer des noms de champs pour l'affichage
                        // Note: PdfPig ne rend pas facilement accessibles les noms réels des champs
                        // On génère donc des noms génériques pour l'affichage
                        for (int i = 0; i < fieldCount; i++)
                        {
                            fieldNames.Add($"Champ_{i + 1}");
                        }
                        
                        Console.WriteLine($"[GetPdfInfo] PDF: {formulaireId}, Pages: {pageCount}, Champs détectés: {fieldCount}");
                    }
                    else
                    {
                        Console.WriteLine($"[GetPdfInfo] Aucun formulaire AcroForm détecté dans {formulaireId}");
                    }
                    
                    return (pageCount, fieldCount, fieldNames, hasForm);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Erreur lecture PDF info: {ex.Message}");
                return (0, 0, new List<string>(), false);
            }
        }
        
        /// <summary>
        /// Sauvegarde un formulaire rempli
        /// </summary>
        public async Task<string> SaveFormulaireRempliAsync(FormulaireRempli formulaire)
        {
            try
            {
                var folderPath = GetOrCreatePatientFormulairesFolder(formulaire.PatientId);
                var fileName = $"{formulaire.FormulaireId}_{DateTime.Now:yyyyMMdd_HHmmss}.json";
                var jsonPath = Path.Combine(folderPath, fileName);

                var options = new JsonSerializerOptions 
                { 
                    WriteIndented = true,
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                };
                
                var json = JsonSerializer.Serialize(formulaire, options);
                await File.WriteAllTextAsync(jsonPath, json);

                return jsonPath;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Erreur lors de la sauvegarde du formulaire: {ex.Message}");
                return string.Empty;
            }
        }

        /// <summary>
        /// Extrait automatiquement les données d'un patient pour remplir un formulaire
        /// </summary>
        /// <param name="patientId">ID du patient</param>
        /// <param name="formulaireId">ID du formulaire (MDPH, PAI, etc.)</param>
        /// <returns>Dictionnaire des données extraites</returns>
        public async Task<Dictionary<string, string>> ExtractPatientDataAsync(string patientId, string formulaireId)
        {
            var data = new Dictionary<string, string>();

            try
            {
                // 1. Charger les métadonnées du patient
                var patientPath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    "MedCompanion",
                    "patients",
                    patientId
                );

                var metadataPath = Path.Combine(patientPath, "patient.json");
                if (!File.Exists(metadataPath))
                {
                    Console.WriteLine($"[ExtractData] patient.json introuvable pour patient: {patientId}");
                    return data;
                }

                var metadataJson = await File.ReadAllTextAsync(metadataPath);
                var metadata = JsonSerializer.Deserialize<PatientMetadata>(metadataJson);

                if (metadata == null)
                {
                    Console.WriteLine($"[ExtractData] Impossible de parser metadata pour: {patientId}");
                    return data;
                }

                // 2. Extraire les données de base depuis les métadonnées
                if (!string.IsNullOrEmpty(metadata.Nom))
                    data["patient_nom_naissance"] = metadata.Nom;

                if (!string.IsNullOrEmpty(metadata.Prenom))
                    data["patient_prenom"] = metadata.Prenom;

                if (!string.IsNullOrEmpty(metadata.DobFormatted))
                    data["patient_date_naissance"] = metadata.DobFormatted;

                // 3. Ajouter date de signature (aujourd'hui)
                data["date_signature"] = DateTime.Now.ToString("dd/MM/yyyy");

                // 4. TODO: Utiliser OpenAI pour extraire plus d'infos depuis les documents
                // (adresse, numéro sécu, etc.) si disponibles dans les notes/documents

                Console.WriteLine($"[ExtractData] {data.Count} champs extraits pour {patientId}");

                return data;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ExtractData] Erreur: {ex.Message}");
                return data;
            }
        }

        /// <summary>
        /// Écrit du texte par-dessus un PDF existant (overlay) aux coordonnées spécifiées
        /// NOUVELLE MÉTHODE - Contourne le problème des formulaires XFA en écrivant directement par-dessus
        /// </summary>
        /// <param name="templatePdfPath">Chemin vers le PDF template (CERAF, etc.)</param>
        /// <param name="formulaireId">ID du formulaire (CERFA_15695, etc.)</param>
        /// <param name="data">Dictionnaire des données à écrire (nom, prenom, etc.)</param>
        /// <param name="outputPath">Chemin du PDF de sortie</param>
        /// <returns>Chemin du PDF rempli ou string.Empty en cas d'erreur</returns>
        public async Task<string> OverlayTextOnPdfAsync(
            string templatePdfPath,
            string formulaireId,
            Dictionary<string, string> data,
            string outputPath)
        {
            try
            {
                Console.WriteLine($"[OverlayPdf] === DÉBUT ===");
                Console.WriteLine($"[OverlayPdf] Template: {templatePdfPath}");
                Console.WriteLine($"[OverlayPdf] FormulaireId: {formulaireId}");
                Console.WriteLine($"[OverlayPdf] Output: {outputPath}");

                // 1. Charger le mapping des coordonnées
                var mappingPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cerfa-coordinates-mapping.json");
                
                if (!File.Exists(mappingPath))
                {
                    var error = $"Fichier mapping coordonnées introuvable: {mappingPath}";
                    Console.WriteLine($"[OverlayPdf] ERREUR: {error}");
                    return string.Empty;
                }

                var mappingJson = await File.ReadAllTextAsync(mappingPath);
                var mappingRoot = JsonSerializer.Deserialize<Dictionary<string, CerfaCoordinatesMapping>>(mappingJson);

                if (mappingRoot == null || !mappingRoot.ContainsKey(formulaireId))
                {
                    var error = $"Mapping introuvable pour formulaire: {formulaireId}";
                    Console.WriteLine($"[OverlayPdf] ERREUR: {error}");
                    return string.Empty;
                }

                var mapping = mappingRoot[formulaireId];
                Console.WriteLine($"[OverlayPdf] Mapping chargé: {mapping.Fields.Count} champs définis");

                // 2. Ouvrir le PDF template
                if (!File.Exists(templatePdfPath))
                {
                    var error = $"PDF template introuvable: {templatePdfPath}";
                    Console.WriteLine($"[OverlayPdf] ERREUR: {error}");
                    return string.Empty;
                }

                // 3. Copier le PDF template vers la destination
                File.Copy(templatePdfPath, outputPath, overwrite: true);
                Console.WriteLine($"[OverlayPdf] PDF copié vers: {outputPath}");

                // 4. Ouvrir le PDF copié et écrire le texte par-dessus
                using (var document = PdfReader.Open(outputPath, PdfDocumentOpenMode.Modify))
                {
                    Console.WriteLine($"[OverlayPdf] PDF ouvert, {document.PageCount} page(s)");

                    // 5. Pour chaque champ dans le mapping
                    foreach (var field in mapping.Fields)
                    {
                        Console.WriteLine($"[OverlayPdf] Traitement: {field.Label} ({field.Id})");

                        // Récupérer la valeur depuis le dictionnaire data
                        if (!data.TryGetValue(field.Id, out var value) || string.IsNullOrWhiteSpace(value))
                        {
                            Console.WriteLine($"[OverlayPdf] Valeur manquante pour: {field.Id}");
                            continue;
                        }

                        // Tronquer si nécessaire
                        if (value.Length > field.MaxLength)
                        {
                            value = value.Substring(0, field.MaxLength);
                            Console.WriteLine($"[OverlayPdf] Valeur tronquée à {field.MaxLength} caractères");
                        }

                        Console.WriteLine($"[OverlayPdf] Écriture: '{value}' à ({field.X}, {field.Y})");

                        // 6. Écrire le texte aux coordonnées spécifiées
                        var page = document.Pages[field.Page - 1]; // Index 0-based
                        using (var gfx = XGraphics.FromPdfPage(page))
                        {
                            // Utiliser Courier avec WinAnsi (police simple et toujours disponible)
                            var font = new XFont("Courier", field.FontSize, XFontStyleEx.Regular,
                                new XPdfFontOptions(PdfFontEncoding.WinAnsi));
                            var brush = XBrushes.Black;

                            // Écrire le texte
                            gfx.DrawString(value, font, brush, new XPoint(field.X, field.Y));
                            Console.WriteLine($"[OverlayPdf] ✓ Texte écrit sur page {field.Page}");
                        }
                    }

                    // 7. Sauvegarder le PDF modifié
                    Console.WriteLine($"[OverlayPdf] Sauvegarde du PDF...");
                    document.Save(outputPath);
                    Console.WriteLine($"[OverlayPdf] ✓ PDF rempli sauvegardé: {outputPath}");
                }

                Console.WriteLine($"[OverlayPdf] === FIN SUCCÈS ===");
                return outputPath;
            }
            catch (Exception ex)
            {
                var errorMsg = $"EXCEPTION dans OverlayTextOnPdfAsync:\n\n" +
                              $"Type: {ex.GetType().Name}\n" +
                              $"Message: {ex.Message}\n\n" +
                              $"StackTrace:\n{ex.StackTrace}";

                Console.WriteLine($"[OverlayPdf] {errorMsg}");
                System.Windows.MessageBox.Show(errorMsg, "Erreur critique",
                    System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);

                return string.Empty;
            }
        }
    }

    /// <summary>
    /// Modèle pour le mapping des coordonnées CERAF
    /// </summary>
    public class CerfaCoordinatesMapping
    {
        public string Description { get; set; } = string.Empty;
        public List<CerfaField> Fields { get; set; } = new();
    }

    /// <summary>
    /// Champ CERAF avec coordonnées
    /// </summary>
    public class CerfaField
    {
        public string Id { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public int X { get; set; }
        public int Y { get; set; }
        public int Page { get; set; }
        public int FontSize { get; set; }
        public int MaxLength { get; set; }
    }

    /// <summary>
    /// Configuration des formulaires
    /// </summary>
    public class FormulairesConfig
    {
        public List<FormulaireTemplate> Formulaires { get; set; } = new();
    }
}
