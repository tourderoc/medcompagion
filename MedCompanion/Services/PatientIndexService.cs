using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using MedCompanion.Models;

namespace MedCompanion.Services
{
    /// <summary>
    /// Service d'indexation et de recherche des patients
    /// </summary>
    public class PatientIndexService
    {
        private readonly string _patientsRoot;
        private List<PatientIndexEntry> _index = new();
        private FileSystemWatcher? _watcher;

        public PatientIndexService()
        {
            var documentsPath = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            _patientsRoot = Path.Combine(documentsPath, "MedCompanion", "patients");
            
            if (!Directory.Exists(_patientsRoot))
            {
                Directory.CreateDirectory(_patientsRoot);
            }
        }

        /// <summary>
        /// Scanne tous les dossiers patients et construit l'index
        /// </summary>
        public async Task ScanAsync()
        {
            await Task.Run(() =>
            {
                var newIndex = new List<PatientIndexEntry>();
                
                if (!Directory.Exists(_patientsRoot))
                    return;

                foreach (var patientDir in Directory.GetDirectories(_patientsRoot))
                {
                    try
                    {
                        var patientJsonPath = Path.Combine(patientDir, "patient.json");
                        
                        if (File.Exists(patientJsonPath))
                        {
                            // Lire depuis patient.json
                            var json = File.ReadAllText(patientJsonPath);
                            var metadata = JsonSerializer.Deserialize<PatientMetadata>(json, new JsonSerializerOptions
                            {
                                PropertyNameCaseInsensitive = true
                            });
                            
                            if (metadata != null && !string.IsNullOrEmpty(metadata.Prenom) && !string.IsNullOrEmpty(metadata.Nom))
                            {
                                newIndex.Add(new PatientIndexEntry
                                {
                                    Id = Path.GetFileName(patientDir),
                                    Prenom = metadata.Prenom,
                                    Nom = metadata.Nom,
                                    Dob = metadata.Dob,
                                    Sexe = metadata.Sexe,
                                    DirectoryPath = patientDir
                                });
                            }
                        }
                        else
                        {
                            // Inférer depuis le nom du dossier (format: Nom_Prenom)
                            var dirName = Path.GetFileName(patientDir);
                            var parts = dirName.Split('_');
                            
                            if (parts.Length >= 2)
                            {
                                newIndex.Add(new PatientIndexEntry
                                {
                                    Id = dirName,
                                    Nom = parts[0],
                                    Prenom = string.Join(" ", parts.Skip(1)),
                                    DirectoryPath = patientDir
                                });
                            }
                        }
                    }
                    catch
                    {
                        // Ignorer les dossiers problématiques
                    }
                }
                
                _index = newIndex;
            });
        }

        /// <summary>
        /// Recherche des patients par nom/prénom
        /// </summary>
        public List<PatientIndexEntry> Search(string query, int maxResults = 10)
        {
            if (string.IsNullOrWhiteSpace(query))
                return new List<PatientIndexEntry>();

            var normalizedQuery = Normalize(query.Trim());
            
            var results = _index
                .Where(p =>
                {
                    var normalizedNom = Normalize(p.Nom);
                    var normalizedPrenom = Normalize(p.Prenom);
                    var normalizedComplet = Normalize(p.NomComplet);
                    
                    return normalizedNom.Contains(normalizedQuery) ||
                           normalizedPrenom.Contains(normalizedQuery) ||
                           normalizedComplet.Contains(normalizedQuery);
                })
                .OrderBy(p =>
                {
                    // Priorité: match exact sur nom > prénom > nom complet
                    var normalizedNom = Normalize(p.Nom);
                    var normalizedPrenom = Normalize(p.Prenom);
                    
                    if (normalizedNom.StartsWith(normalizedQuery))
                        return 0;
                    if (normalizedPrenom.StartsWith(normalizedQuery))
                        return 1;
                    return 2;
                })
                .ThenBy(p => p.Nom)
                .ThenBy(p => p.Prenom)
                .Take(maxResults)
                .ToList();

            return results;
        }

        /// <summary>
        /// Crée ou met à jour un patient
        /// </summary>
        public (bool success, string message, string? id, string? path) Upsert(PatientMetadata metadata)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(metadata.Prenom) || string.IsNullOrWhiteSpace(metadata.Nom))
                {
                    return (false, "Prénom et nom requis", null, null);
                }

                // Créer l'ID (Nom_Prenom)
                var id = $"{metadata.Nom}_{metadata.Prenom.Replace(" ", "_")}";
                var patientDir = Path.Combine(_patientsRoot, id);
                
                // Créer le dossier si nécessaire
                if (!Directory.Exists(patientDir))
                {
                    Directory.CreateDirectory(patientDir);
                }
                
                // Créer le sous-dossier de l'année courante
                var yearDir = Path.Combine(patientDir, DateTime.Now.Year.ToString());
                if (!Directory.Exists(yearDir))
                {
                    Directory.CreateDirectory(yearDir);
                }

                // Écrire patient.json
                var patientJsonPath = Path.Combine(patientDir, "patient.json");
                var json = JsonSerializer.Serialize(metadata, new JsonSerializerOptions
                {
                    WriteIndented = true,
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase
                });
                File.WriteAllText(patientJsonPath, json, Encoding.UTF8);

                // Mettre à jour l'index
                var existingIndex = _index.FirstOrDefault(p => p.Id == id);
                if (existingIndex != null)
                {
                    _index.Remove(existingIndex);
                }
                
                _index.Add(new PatientIndexEntry
                {
                    Id = id,
                    Prenom = metadata.Prenom,
                    Nom = metadata.Nom,
                    Dob = metadata.Dob,
                    Sexe = metadata.Sexe,
                    DirectoryPath = patientDir
                });

                return (true, "Patient créé/mis à jour avec succès", id, patientDir);
            }
            catch (Exception ex)
            {
                return (false, $"Erreur: {ex.Message}", null, null);
            }
        }

        /// <summary>
        /// Récupère les métadonnées d'un patient par ID
        /// </summary>
        public PatientMetadata? GetMetadata(string id)
        {
            var entry = _index.FirstOrDefault(p => p.Id == id);
            if (entry == null)
                return null;

            var patientJsonPath = Path.Combine(entry.DirectoryPath, "patient.json");
            if (!File.Exists(patientJsonPath))
                return null;

            try
            {
                var json = File.ReadAllText(patientJsonPath);
                return JsonSerializer.Deserialize<PatientMetadata>(json, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Active le monitoring des changements de fichiers
        /// </summary>
        public void StartWatching()
        {
            if (_watcher != null)
                return;

            _watcher = new FileSystemWatcher(_patientsRoot)
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite,
                Filter = "patient.json",
                IncludeSubdirectories = true,
                EnableRaisingEvents = true
            };

            _watcher.Changed += async (s, e) => await ScanAsync();
            _watcher.Created += async (s, e) => await ScanAsync();
            _watcher.Deleted += async (s, e) => await ScanAsync();
            _watcher.Renamed += async (s, e) => await ScanAsync();
        }

        /// <summary>
        /// Arrête le monitoring
        /// </summary>
        public void StopWatching()
        {
            _watcher?.Dispose();
            _watcher = null;
        }

        /// <summary>
        /// Normalise une chaîne pour la recherche (supprime les accents et met en minuscules)
        /// </summary>
        private string Normalize(string text)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;

            var normalized = text.Normalize(NormalizationForm.FormD);
            var result = new StringBuilder();

            foreach (var c in normalized)
            {
                var category = CharUnicodeInfo.GetUnicodeCategory(c);
                if (category != UnicodeCategory.NonSpacingMark)
                {
                    result.Append(c);
                }
            }

            return result.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();
        }

        /// <summary>
        /// Récupère toutes les notes d'un patient triées par date (décroissante)
        /// </summary>
        public List<(string filePath, DateTime date, string preview)> GetPatientNotes(string patientId)
        {
            var entry = _index.FirstOrDefault(p => p.Id == patientId);
            if (entry == null)
                return new List<(string, DateTime, string)>();

            var notes = new List<(string filePath, DateTime date, string preview)>();

            try
            {
                foreach (var yearDir in Directory.GetDirectories(entry.DirectoryPath).Where(d => int.TryParse(Path.GetFileName(d), out _)))
                {
                    foreach (var mdFile in Directory.GetFiles(yearDir, "*.md"))
                    {
                        try
                        {
                            var content = File.ReadAllText(mdFile);
                            var lines = content.Split('\n');
                            
                            // Extraire la date depuis le nom du fichier (format: YYYY-MM-DD_HHmm_...)
                            var fileName = Path.GetFileNameWithoutExtension(mdFile);
                            var datePart = fileName.Split('_')[0];
                            
                            if (DateTime.TryParse(datePart, out var fileDate))
                            {
                                // Extraire un aperçu (première ligne non-YAML)
                                var preview = "Note structurée";
                                bool inYaml = false;
                                foreach (var line in lines)
                                {
                                    if (line.Trim() == "---")
                                    {
                                        inYaml = !inYaml;
                                        continue;
                                    }
                                    if (!inYaml && !string.IsNullOrWhiteSpace(line))
                                    {
                                        preview = line.Trim();
                                        if (preview.Length > 60)
                                            preview = preview.Substring(0, 60) + "...";
                                        break;
                                    }
                                }
                                
                                notes.Add((mdFile, fileDate, preview));
                            }
                        }
                        catch
                        {
                            // Ignorer les fichiers problématiques
                        }
                    }
                }
            }
            catch
            {
                // Ignorer les erreurs de lecture
            }

            return notes.OrderByDescending(n => n.date).ToList();
        }
    }
}
