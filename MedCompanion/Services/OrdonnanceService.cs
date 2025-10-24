using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MedCompanion.Models;

namespace MedCompanion.Services;

public class OrdonnanceService
{
    private readonly LetterService _letterService;
    private readonly StorageService _storageService;
    private readonly AppSettings _settings;
    
    public OrdonnanceService(LetterService letterService, StorageService storageService)
    {
        _letterService = letterService;
        _storageService = storageService;
        _settings = new AppSettings();
    }
    
    /// <summary>
    /// Génère le contenu Markdown d'une ordonnance IDE
    /// </summary>
    public string GenerateOrdonnanceIDEMarkdown(OrdonnanceIDE ordonnance)
    {
        var sb = new StringBuilder();
        
        // Titre du document
        sb.AppendLine("# ORDONNANCE DE SOINS INFIRMIERS À DOMICILE");
        sb.AppendLine();
        
        // Informations patient
        sb.AppendLine($"**Date :** {ordonnance.DateCreation:dd/MM/yyyy}");
        sb.AppendLine();
        sb.AppendLine($"Patient : **{ordonnance.Patient}**");
        
        if (!string.IsNullOrEmpty(ordonnance.DateNaissance))
        {
            sb.AppendLine($"Né(e) le : {ordonnance.DateNaissance}");
        }
        
        sb.AppendLine();
        sb.AppendLine("---");
        sb.AppendLine();
        
        // Objet
        sb.AppendLine("**Objet :** Prescription de soins infirmiers à domicile – Administration de traitements et surveillance hémodynamique.");
        sb.AppendLine();
        
        // Corps principal
        sb.AppendLine("Je soussigné(e), médecin prescripteur, demande la mise en place des soins infirmiers suivants :");
        sb.AppendLine();
        
        // Soins prescrits
        sb.AppendLine(ordonnance.SoinsPrescrits);
        sb.AppendLine();
        
        // Durée
        sb.AppendLine("---");
        sb.AppendLine();
        sb.AppendLine($"**Durée :** {ordonnance.Duree}");
        
        if (!string.IsNullOrEmpty(ordonnance.Renouvelable))
        {
            sb.AppendLine($", renouvelable {ordonnance.Renouvelable}.");
        }
        
        sb.AppendLine();
        sb.AppendLine("**Documents joints :** copie de l'ordonnance médicamenteuse en cours et coordonnées du médecin prescripteur.");
        
        return sb.ToString();
    }
    
    /// <summary>
    /// Sauvegarde une ordonnance IDE (Markdown + DOCX) et retourne les chemins
    /// </summary>
    public (bool success, string message, string? mdPath, string? docxPath) SaveOrdonnanceIDE(
        string patientName,
        OrdonnanceIDE ordonnance)
    {
        try
        {
            // CORRECTION : Utiliser StorageService.GetPatientDirectory() pour avoir le bon format
            var patientDir = _storageService.GetPatientDirectory(patientName);
            var ordonnancesDir = Path.Combine(patientDir, "ordonnances");
            
            if (!Directory.Exists(ordonnancesDir))
            {
                Directory.CreateDirectory(ordonnancesDir);
            }
            
            // Générer nom de fichier avec timestamp
            var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var fileName = $"IDE_{timestamp}";
            var mdPath = Path.Combine(ordonnancesDir, $"{fileName}.md");
            
            // Générer le contenu Markdown
            var markdown = GenerateOrdonnanceIDEMarkdown(ordonnance);
            
            // Sauvegarder le Markdown
            File.WriteAllText(mdPath, markdown, Encoding.UTF8);
            
            System.Diagnostics.Debug.WriteLine($"[SaveOrdonnanceIDE] Markdown sauvegardé: {mdPath}");
            
            // Exporter en DOCX
            var (exportSuccess, exportMessage, docxPath) = _letterService.ExportToDocx(
                patientName,
                markdown,
                mdPath
            );
            
            System.Diagnostics.Debug.WriteLine($"[SaveOrdonnanceIDE] Export DOCX - Success: {exportSuccess}, Message: {exportMessage}, Path: {docxPath ?? "NULL"}");
            
            if (exportSuccess && !string.IsNullOrEmpty(docxPath))
            {
                System.Diagnostics.Debug.WriteLine($"[SaveOrdonnanceIDE] ✅ DOCX créé avec succès: {docxPath}");
                return (true, "✅ Ordonnance IDE générée et exportée en DOCX", mdPath, docxPath);
            }
            else
            {
                System.Diagnostics.Debug.WriteLine($"[SaveOrdonnanceIDE] ❌ DOCX NON créé - Erreur: {exportMessage}");
                return (true, $"⚠️ Ordonnance sauvegardée mais erreur export DOCX: {exportMessage}", mdPath, null);
            }
        }
        catch (Exception ex)
        {
            return (false, $"Erreur lors de la sauvegarde: {ex.Message}", null, null);
        }
    }
    
    /// <summary>
    /// Récupère toutes les ordonnances IDE d'un patient
    /// </summary>
    public List<(DateTime date, string type, string preview, string mdPath, string? docxPath)> GetOrdonnances(string patientName)
    {
        var result = new List<(DateTime, string, string, string, string?)>();
        
        try
        {
            // CORRECTION : Utiliser StorageService.GetPatientDirectory() pour avoir le bon format
            var patientDir = _storageService.GetPatientDirectory(patientName);
            var ordonnancesDir = Path.Combine(patientDir, "ordonnances");
            
            if (!Directory.Exists(ordonnancesDir))
            {
                return result;
            }
            
            // Récupérer tous les fichiers .md
            var mdFiles = Directory.GetFiles(ordonnancesDir, "*.md", SearchOption.TopDirectoryOnly);
            
            foreach (var mdFile in mdFiles)
            {
                var fileName = Path.GetFileName(mdFile);
                var fileInfo = new FileInfo(mdFile);
                
                // Détecter le type
                string type = fileName.StartsWith("IDE_", StringComparison.OrdinalIgnoreCase) 
                    ? "IDE" 
                    : "Autre";
                
                // Lire le preview (première ligne du contenu)
                string preview = "Ordonnance de soins infirmiers à domicile";
                try
                {
                    var lines = File.ReadAllLines(mdFile);
                    if (lines.Length > 0)
                    {
                        preview = lines.FirstOrDefault(l => !string.IsNullOrWhiteSpace(l) && !l.StartsWith("Dr ")) 
                            ?? preview;
                        if (preview.Length > 50)
                        {
                            preview = preview.Substring(0, 50) + "...";
                        }
                    }
                }
                catch { }
                
                // Chercher le DOCX correspondant
                var docxPath = Path.ChangeExtension(mdFile, ".docx");
                if (!File.Exists(docxPath))
                {
                    docxPath = null;
                }
                
                result.Add((fileInfo.LastWriteTime, type, preview, mdFile, docxPath));
            }
            
            // NOUVEAU : Chercher les .docx orphelins (sans .md correspondant)
            var docxFiles = Directory.GetFiles(ordonnancesDir, "*.docx", SearchOption.TopDirectoryOnly);
            
            foreach (var docxFile in docxFiles)
            {
                var mdFile = Path.ChangeExtension(docxFile, ".md");
                
                // Si le .md n'existe pas, c'est un orphelin
                if (!File.Exists(mdFile))
                {
                    var fileName = Path.GetFileName(docxFile);
                    var fileInfo = new FileInfo(docxFile);
                    
                    // Détecter le type
                    string type = fileName.StartsWith("IDE_", StringComparison.OrdinalIgnoreCase) 
                        ? "IDE" 
                        : "Autre";
                    
                    string preview = "Ordonnance (DOCX uniquement)";
                    
                    // Utiliser le chemin du .docx comme "mdPath" pour la suppression
                    result.Add((fileInfo.LastWriteTime, type, preview, docxFile, docxFile));
                }
            }
            
            // Trier par date décroissante
            result = result.OrderByDescending(r => r.Item1).ToList();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[OrdonnanceService] Erreur GetOrdonnances: {ex.Message}");
        }
        
        return result;
    }
    
    /// <summary>
    /// Supprime une ordonnance (MD + DOCX, ou juste DOCX orphelin)
    /// </summary>
    public (bool success, string message) DeleteOrdonnance(string filePath)
    {
        try
        {
            // Déterminer si c'est un .md ou un .docx orphelin
            var extension = Path.GetExtension(filePath).ToLower();
            
            if (extension == ".md")
            {
                // Cas normal : supprimer .md + .docx
                if (File.Exists(filePath))
                {
                    File.Delete(filePath);
                }
                
                var docxPath = Path.ChangeExtension(filePath, ".docx");
                if (File.Exists(docxPath))
                {
                    File.Delete(docxPath);
                }
            }
            else if (extension == ".docx")
            {
                // Cas orphelin : supprimer uniquement le .docx
                if (File.Exists(filePath))
                {
                    File.Delete(filePath);
                }
            }
            
            return (true, "✅ Ordonnance supprimée");
        }
        catch (Exception ex)
        {
            return (false, $"Erreur lors de la suppression: {ex.Message}");
        }
    }
}
