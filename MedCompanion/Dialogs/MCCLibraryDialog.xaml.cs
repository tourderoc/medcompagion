using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MedCompanion.Models;
using MedCompanion.Services;

namespace MedCompanion.Dialogs;

public partial class MCCLibraryDialog : Window
{
    private readonly MCCLibraryService _mccLibrary;
    private List<MCCDisplayItem> _allMCCs = new();
    private List<MCCDisplayItem> _filteredMCCs = new();
    private MCCModel? _selectedMCC;
    
    public MCCModel? SelectedMCC => _selectedMCC;
    public bool ShouldGenerate { get; private set; }
    
    public MCCLibraryDialog(MCCLibraryService mccLibrary)
    {
        InitializeComponent();
        _mccLibrary = mccLibrary;
        Loaded += MCCLibraryDialog_Loaded;
    }
    
    private void MCCLibraryDialog_Loaded(object sender, RoutedEventArgs e)
    {
        LoadMCCs();
    }
    
    private void LoadMCCs()
    {
        try
        {
            var mccs = _mccLibrary.GetAllMCCs();
            
            _allMCCs = mccs.Select(mcc => new MCCDisplayItem
            {
                MCC = mcc,
                Name = mcc.Name,
                CreatedDisplay = mcc.Created.ToString("dd/MM/yyyy"),
                UsageCount = mcc.UsageCount,
                KeywordsPreview = mcc.Keywords != null && mcc.Keywords.Count > 0
                    ? string.Join(", ", mcc.Keywords.Take(3)) + (mcc.Keywords.Count > 3 ? "..." : "")
                    : "Aucun",
                Semantic = mcc.Semantic ?? new SemanticAnalysis()
            }).ToList();
            
            _filteredMCCs = new List<MCCDisplayItem>(_allMCCs);
            UpdateList();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Erreur chargement MCC :\n\n{ex.Message}", "Erreur",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
    
    private void UpdateList()
    {
        MCCListBox.ItemsSource = null;
        MCCListBox.ItemsSource = _filteredMCCs;
        
        var count = _filteredMCCs.Count;
        CountLabel.Text = count == 0 ? "Aucun MCC" :
                         count == 1 ? "1 MCC" :
                         $"{count} MCCs";
    }
    
    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        var query = SearchBox.Text.Trim().ToLower();
        
        if (string.IsNullOrEmpty(query))
        {
            _filteredMCCs = new List<MCCDisplayItem>(_allMCCs);
        }
        else
        {
            _filteredMCCs = _allMCCs.Where(mcc =>
                mcc.Name.ToLower().Contains(query) ||
                (mcc.MCC.Keywords != null && mcc.MCC.Keywords.Any(k => k.ToLower().Contains(query))) ||
                (mcc.MCC.Semantic?.DocType?.ToLower().Contains(query) ?? false) ||
                (mcc.MCC.Semantic?.Audience?.ToLower().Contains(query) ?? false)
            ).ToList();
        }
        
        UpdateList();
    }
    
    private void MCCListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (MCCListBox.SelectedItem is MCCDisplayItem displayItem)
        {
            _selectedMCC = displayItem.MCC;
            DisplayMCCDetails(displayItem.MCC);
            
            // Activer les boutons
            GenerateButton.IsEnabled = true;
            DeleteButton.IsEnabled = true;
        }
        else
        {
            _selectedMCC = null;
            ClearDetails();
            
            // Désactiver les boutons
            GenerateButton.IsEnabled = false;
            DeleteButton.IsEnabled = false;
        }
    }
    
    private void DisplayMCCDetails(MCCModel mcc)
    {
        // En-tête
        PreviewTitle.Text = mcc.Name;
        PreviewSubtitle.Text = mcc.Semantic != null
            ? $"{mcc.Semantic.DocType} • {mcc.Semantic.Audience}"
            : "Informations sémantiques non disponibles";
        
        // Stats
        UsageStats.Text = $"📊 {mcc.UsageCount} utilisations";
        DateStats.Text = $"📅 Créé le {mcc.Created:dd/MM/yyyy}";
        if (mcc.LastModified != mcc.Created)
        {
            DateStats.Text += $"\n✏️ Modifié le {mcc.LastModified:dd/MM/yyyy}";
        }
        
        // Template
        TemplatePreview.Text = mcc.TemplateMarkdown ?? "Template non disponible";
        
        // Variables - EXTRAIRE depuis le template Markdown
        var variables = ExtractVariablesFromTemplate(mcc.TemplateMarkdown);
        if (variables.Count > 0)
        {
            VariablesText.Text = string.Join(", ", variables.Select(v => $"{{{{{v}}}}}"));
        }
        else
        {
            VariablesText.Text = "Aucune variable détectée";
        }
        
        // Analyse sémantique
        if (mcc.Semantic != null)
        {
            SemanticType.Text = mcc.Semantic.DocType ?? "-";
            SemanticAudience.Text = mcc.Semantic.Audience ?? "-";
            SemanticAge.Text = mcc.Semantic.AgeGroup ?? "-";
            SemanticTone.Text = mcc.Semantic.Tone ?? "-";
            
            // Mots-clés
            if (mcc.Semantic.ClinicalKeywords != null && mcc.Semantic.ClinicalKeywords.Count > 0)
            {
                KeywordsList.ItemsSource = mcc.Semantic.ClinicalKeywords;
            }
            else
            {
                KeywordsList.ItemsSource = new List<string> { "Aucun" };
            }
            
            // Structure
            if (mcc.Semantic.Sections != null && mcc.Semantic.Sections.Count > 0)
            {
                StructureList.ItemsSource = mcc.Semantic.Sections.ToList();
            }
            else
            {
                StructureList.ItemsSource = new List<KeyValuePair<string, string>>
                {
                    new KeyValuePair<string, string>("Structure", "Non analysée")
                };
            }
        }
        else
        {
            SemanticType.Text = "Non disponible";
            SemanticAudience.Text = "-";
            SemanticAge.Text = "-";
            SemanticTone.Text = "-";
            KeywordsList.ItemsSource = new List<string> { "Non disponible" };
            StructureList.ItemsSource = new List<KeyValuePair<string, string>>();
        }
    }
    
    private void ClearDetails()
    {
        PreviewTitle.Text = "Sélectionnez un MCC";
        PreviewSubtitle.Text = "";
        UsageStats.Text = "📊 0 utilisations";
        DateStats.Text = "";
        TemplatePreview.Text = "Sélectionnez un MCC dans la liste pour voir son aperçu...";
        VariablesText.Text = "Aucune";
        
        SemanticType.Text = "-";
        SemanticAudience.Text = "-";
        SemanticAge.Text = "-";
        SemanticTone.Text = "-";
        KeywordsList.ItemsSource = null;
        StructureList.ItemsSource = null;
    }
    
    private void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        LoadMCCs();
        MessageBox.Show("Liste rafraîchie !", "Info", MessageBoxButton.OK, MessageBoxImage.Information);
    }
    
    private void GenerateButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedMCC == null)
        {
            MessageBox.Show("Veuillez sélectionner un MCC.", "Info", 
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        
        // Incrémenter le compteur d'utilisation
        _selectedMCC.UsageCount++;
        _mccLibrary.UpdateMCC(_selectedMCC);
        
        ShouldGenerate = true;
        DialogResult = true;
        Close();
    }
    
    private void DeleteButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedMCC == null)
        {
            MessageBox.Show("Veuillez sélectionner un MCC.", "Info", 
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        
        var result = MessageBox.Show(
            $"Êtes-vous sûr de vouloir supprimer ce MCC ?\n\n" +
            $"Nom : {_selectedMCC.Name}\n" +
            $"Utilisations : {_selectedMCC.UsageCount}\n\n" +
            "Cette action est irréversible.",
            "Confirmer la suppression",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning
        );
        
        if (result == MessageBoxResult.Yes)
        {
            var (success, message) = _mccLibrary.DeleteMCC(_selectedMCC.Id);
            
            if (success)
            {
                MessageBox.Show("✅ MCC supprimé avec succès", "Succès",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                LoadMCCs();
            }
            else
            {
                MessageBox.Show($"❌ Erreur : {message}", "Erreur",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
    
    /// <summary>
    /// Extrait les variables d'un template en détectant les placeholders {{Variable}}
    /// </summary>
    private List<string> ExtractVariablesFromTemplate(string? templateContent)
    {
        if (string.IsNullOrWhiteSpace(templateContent))
            return new List<string>();
        
        var matches = System.Text.RegularExpressions.Regex.Matches(templateContent, @"\{\{([^}]+)\}\}");
        return matches
            .Cast<System.Text.RegularExpressions.Match>()
            .Select(m => m.Groups[1].Value.Trim())
            .Distinct()
            .OrderBy(v => v)
            .ToList();
    }
}

/// <summary>
/// Classe pour l'affichage des MCC dans la liste
/// </summary>
public class MCCDisplayItem
{
    public MCCModel MCC { get; set; } = null!;
    public string Name { get; set; } = string.Empty;
    public string CreatedDisplay { get; set; } = string.Empty;
    public int UsageCount { get; set; }
    public string KeywordsPreview { get; set; } = string.Empty;
    public SemanticAnalysis Semantic { get; set; } = new();
}
