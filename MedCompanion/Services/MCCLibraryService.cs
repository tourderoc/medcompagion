using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using MedCompanion.Models;

namespace MedCompanion.Services
{
    /// <summary>
    /// Service pour gérer la bibliothèque de Modèles de Communication Clinique (MCC)
    /// Gestion du stockage, recherche intelligente, statistiques
    /// </summary>
    public class MCCLibraryService
    {
        private readonly string _libraryPath;
        private Dictionary<string, MCCModel> _library;
        private readonly JsonSerializerOptions _jsonOptions;

        public MCCLibraryService()
        {
            // Initialiser le chemin de la bibliothèque
            var appData = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "MedCompanion"
            );
            
            if (!Directory.Exists(appData))
            {
                Directory.CreateDirectory(appData);
            }

            _libraryPath = Path.Combine(appData, "mcc-library.json");
            
            _jsonOptions = new JsonSerializerOptions 
            { 
                WriteIndented = true,
                PropertyNameCaseInsensitive = true
            };

            _library = new Dictionary<string, MCCModel>();
            LoadLibrary();
        }

        #region Chargement et Sauvegarde

        /// <summary>
        /// Charge la bibliothèque MCC depuis le fichier JSON
        /// </summary>
        private void LoadLibrary()
        {
            try
            {
                if (!File.Exists(_libraryPath))
                {
                    System.Diagnostics.Debug.WriteLine("[MCCLibrary] Fichier bibliothèque non trouvé, création d'une nouvelle bibliothèque");
                    _library = new Dictionary<string, MCCModel>();
                    SaveLibrary();
                    return;
                }

                var json = File.ReadAllText(_libraryPath);
                var loadedLibrary = JsonSerializer.Deserialize<Dictionary<string, MCCModel>>(json, _jsonOptions);
                
                _library = loadedLibrary ?? new Dictionary<string, MCCModel>();
                
                System.Diagnostics.Debug.WriteLine($"[MCCLibrary] {_library.Count} MCC chargés depuis {_libraryPath}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[MCCLibrary] Erreur chargement : {ex.Message}");
                _library = new Dictionary<string, MCCModel>();
            }
        }

        /// <summary>
        /// Sauvegarde la bibliothèque MCC dans le fichier JSON
        /// </summary>
        private (bool success, string message) SaveLibrary()
        {
            try
            {
                var json = JsonSerializer.Serialize(_library, _jsonOptions);
                File.WriteAllText(_libraryPath, json);
                
                System.Diagnostics.Debug.WriteLine($"[MCCLibrary] {_library.Count} MCC sauvegardés dans {_libraryPath}");
                return (true, "Bibliothèque sauvegardée avec succès");
            }
            catch (Exception ex)
            {
                var errorMsg = $"Erreur de sauvegarde : {ex.Message}";
                System.Diagnostics.Debug.WriteLine($"[MCCLibrary] {errorMsg}");
                return (false, errorMsg);
            }
        }

        #endregion

        #region CRUD Operations

        /// <summary>
        /// Ajoute un nouveau MCC à la bibliothèque
        /// </summary>
        public (bool success, string message) AddMCC(MCCModel mcc)
        {
            try
            {
                if (string.IsNullOrEmpty(mcc.Id))
                {
                    return (false, "ID du MCC invalide");
                }

                if (_library.ContainsKey(mcc.Id))
                {
                    return (false, $"Un MCC avec l'ID '{mcc.Id}' existe déjà");
                }

                _library[mcc.Id] = mcc;
                var saveResult = SaveLibrary();
                
                if (saveResult.success)
                {
                    System.Diagnostics.Debug.WriteLine($"[MCCLibrary] MCC ajouté : {mcc.Name} ({mcc.Id})");
                    return (true, "MCC ajouté avec succès");
                }
                
                return saveResult;
            }
            catch (Exception ex)
            {
                return (false, $"Erreur lors de l'ajout : {ex.Message}");
            }
        }

        /// <summary>
        /// Récupère un MCC par son ID
        /// </summary>
        public MCCModel GetMCC(string mccId)
        {
            return _library.TryGetValue(mccId, out var mcc) ? mcc : null;
        }

        /// <summary>
        /// Récupère tous les MCC de la bibliothèque
        /// </summary>
        public List<MCCModel> GetAllMCCs()
        {
            return _library.Values.ToList();
        }

        /// <summary>
        /// Met à jour un MCC existant
        /// </summary>
        public (bool success, string message) UpdateMCC(MCCModel mcc)
        {
            try
            {
                if (!_library.ContainsKey(mcc.Id))
                {
                    return (false, "MCC introuvable");
                }

                mcc.LastModified = DateTime.Now;
                _library[mcc.Id] = mcc;
                
                var saveResult = SaveLibrary();
                
                if (saveResult.success)
                {
                    System.Diagnostics.Debug.WriteLine($"[MCCLibrary] MCC mis à jour : {mcc.Name} ({mcc.Id})");
                    return (true, "MCC mis à jour avec succès");
                }
                
                return saveResult;
            }
            catch (Exception ex)
            {
                return (false, $"Erreur lors de la mise à jour : {ex.Message}");
            }
        }

        /// <summary>
        /// Supprime un MCC de la bibliothèque
        /// </summary>
        public (bool success, string message) DeleteMCC(string mccId)
        {
            try
            {
                if (!_library.ContainsKey(mccId))
                {
                    return (false, "MCC introuvable");
                }

                var mcc = _library[mccId];
                _library.Remove(mccId);
                
                var saveResult = SaveLibrary();
                
                if (saveResult.success)
                {
                    System.Diagnostics.Debug.WriteLine($"[MCCLibrary] MCC supprimé : {mcc.Name} ({mccId})");
                    return (true, "MCC supprimé avec succès");
                }
                
                return saveResult;
            }
            catch (Exception ex)
            {
                return (false, $"Erreur lors de la suppression : {ex.Message}");
            }
        }

        #endregion

        #region Recherche Intelligente

        /// <summary>
        /// Trouve le meilleur MCC selon le type de document et les métadonnées
        /// </summary>
        public MCCModel FindBestMCC(string docType, Dictionary<string, string> metadata)
        {
            try
            {
                // Filtrer par type de document et statut actif
                var candidates = _library.Values
                    .Where(m => m.Semantic?.DocType == docType && 
                               (m.Status == MCCStatus.Active || m.Status == MCCStatus.Validated))
                    .ToList();

                if (!candidates.Any())
                {
                    System.Diagnostics.Debug.WriteLine($"[MCCLibrary] Aucun MCC trouvé pour type '{docType}'");
                    return null;
                }

                // Scorer chaque candidat
                var scored = candidates.Select(mcc => new
                {
                    MCC = mcc,
                    Score = CalculateMatchScore(mcc, metadata)
                })
                .OrderByDescending(x => x.Score)
                .ToList();

                var best = scored.FirstOrDefault();
                
                if (best != null)
                {
                    System.Diagnostics.Debug.WriteLine(
                        $"[MCCLibrary] Meilleur MCC trouvé : {best.MCC.Name} (score: {best.Score:F2})"
                    );
                }

                return best?.MCC;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[MCCLibrary] Erreur recherche : {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Calcule le score de correspondance entre un MCC et les métadonnées
        /// Algorithme de scoring pondéré
        /// </summary>
        private double CalculateMatchScore(MCCModel mcc, Dictionary<string, string> metadata)
        {
            double score = 0;

            // Type de document exact → +50 points (obligatoire, déjà filtré)
            score += 50;

            // Correspondance audience → +30 points
            if (metadata.TryGetValue("audience", out var audience) && 
                mcc.Semantic?.Audience == audience)
            {
                score += 30;
            }

            // Correspondance tranche d'âge → +20 points
            if (metadata.TryGetValue("age_group", out var ageGroup) && 
                mcc.Semantic?.AgeGroup == ageGroup)
            {
                score += 20;
            }

            // Correspondance ton → +15 points
            if (metadata.TryGetValue("tone", out var tone) && 
                mcc.Semantic?.Tone == tone)
            {
                score += 15;
            }

            // Qualité (rating moyen) → jusqu'à +50 points
            if (mcc.TotalRatings > 0)
            {
                score += (mcc.AverageRating / 5.0) * 50; // Normaliser sur 50 points max
            }

            // Popularité (usage) → jusqu'à +20 points
            // Utiliser log pour éviter biais des très utilisés
            if (mcc.UsageCount > 0)
            {
                score += Math.Log(mcc.UsageCount + 1) * 5;
            }

            // Bonus pour statut Validated → +10 points
            if (mcc.Status == MCCStatus.Validated)
            {
                score += 10;
            }

            return score;
        }

        #endregion

        #region Statistiques et Filtres

        /// <summary>
        /// Incrémente le compteur d'utilisation d'un MCC
        /// </summary>
        public void IncrementUsage(string mccId)
        {
            if (_library.TryGetValue(mccId, out var mcc))
            {
                mcc.UsageCount++;
                mcc.LastModified = DateTime.Now;
                SaveLibrary();
                
                System.Diagnostics.Debug.WriteLine($"[MCCLibrary] Usage incrémenté : {mcc.Name} (total: {mcc.UsageCount})");
            }
        }

        /// <summary>
        /// Récupère les statistiques globales de la bibliothèque
        /// </summary>
        public Dictionary<string, object> GetStatistics()
        {
            var stats = new Dictionary<string, object>
            {
                ["total_mccs"] = _library.Count,
                ["active_mccs"] = _library.Values.Count(m => m.Status == MCCStatus.Active),
                ["validated_mccs"] = _library.Values.Count(m => m.Status == MCCStatus.Validated),
                ["deprecated_mccs"] = _library.Values.Count(m => m.Status == MCCStatus.Deprecated),
                ["draft_mccs"] = _library.Values.Count(m => m.Status == MCCStatus.Draft),
                ["total_usage"] = _library.Values.Sum(m => m.UsageCount)
            };

            // Calculer rating moyen (uniquement MCC avec ratings)
            var ratedMccs = _library.Values.Where(m => m.TotalRatings > 0).ToList();
            if (ratedMccs.Any())
            {
                stats["average_rating"] = ratedMccs.Average(m => m.AverageRating);
                stats["total_ratings"] = ratedMccs.Sum(m => m.TotalRatings);
            }
            else
            {
                stats["average_rating"] = 0.0;
                stats["total_ratings"] = 0;
            }

            return stats;
        }

        /// <summary>
        /// Récupère les MCC par statut
        /// </summary>
        public List<MCCModel> GetMCCsByStatus(MCCStatus status)
        {
            return _library.Values
                .Where(m => m.Status == status)
                .OrderByDescending(m => m.LastModified)
                .ToList();
        }

        /// <summary>
        /// Récupère les MCC les plus utilisés
        /// </summary>
        public List<MCCModel> GetTopUsedMCCs(int count = 10)
        {
            return _library.Values
                .OrderByDescending(m => m.UsageCount)
                .Take(count)
                .ToList();
        }

        /// <summary>
        /// Récupère les MCC les mieux notés
        /// </summary>
        public List<MCCModel> GetTopRatedMCCs(int count = 10, int minRatings = 3)
        {
            return _library.Values
                .Where(m => m.TotalRatings >= minRatings)
                .OrderByDescending(m => m.AverageRating)
                .ThenByDescending(m => m.TotalRatings)
                .Take(count)
                .ToList();
        }

        /// <summary>
        /// Récupère les MCC récemment créés
        /// </summary>
        public List<MCCModel> GetRecentMCCs(int count = 10)
        {
            return _library.Values
                .OrderByDescending(m => m.Created)
                .Take(count)
                .ToList();
        }

        /// <summary>
        /// Recherche de MCC par nom (partiel)
        /// </summary>
        public List<MCCModel> SearchByName(string searchTerm)
        {
            if (string.IsNullOrWhiteSpace(searchTerm))
            {
                return GetAllMCCs();
            }

            return _library.Values
                .Where(m => m.Name.Contains(searchTerm, StringComparison.OrdinalIgnoreCase))
                .OrderBy(m => m.Name)
                .ToList();
        }

        /// <summary>
        /// Obtient le nombre total de MCC dans la bibliothèque
        /// </summary>
        public int GetCount()
        {
            return _library.Count;
        }

        /// <summary>
        /// Vérifie si un ID de MCC existe
        /// </summary>
        public bool Exists(string mccId)
        {
            return _library.ContainsKey(mccId);
        }

        #endregion
    }
}
