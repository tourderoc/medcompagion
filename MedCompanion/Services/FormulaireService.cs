using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using MedCompanion.Models;
using UglyToad.PdfPig;
using UglyToad.PdfPig.AcroForms;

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
                
                using (var document = PdfDocument.Open(pdfPath))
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
                using (var document = PdfDocument.Open(pdfPath))
                {
                    var pageCount = document.NumberOfPages;
                    var hasForm = document.TryGetForm(out var form);
                    var fieldNames = new List<string>();
                    var fieldCount = 0;
                    
                    if (hasForm && form != null)
                    {
                        fieldCount = form.Fields.Count;
                        // Générer des noms génériques pour l'affichage
                        fieldNames = Enumerable.Range(1, fieldCount)
                            .Select(i => $"Champ_{i}")
                            .ToList();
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
    }

    /// <summary>
    /// Configuration des formulaires
    /// </summary>
    public class FormulairesConfig
    {
        public List<FormulaireTemplate> Formulaires { get; set; } = new();
    }
}
