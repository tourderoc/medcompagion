using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using MedCompanion.Models;
using MedCompanion.Services;

namespace MedCompanion.Dialogs
{
    public partial class PromptsAnalysisDialog : Window
    {
        private readonly PromptConfigService _promptService;
        private List<PromptConfig> _allPrompts;
        private PromptConfig? _selectedPrompt;
        
        public PromptsAnalysisDialog()
        {
            InitializeComponent();
            
            try
            {
                _promptService = new PromptConfigService();
                _allPrompts = _promptService.GetAllPrompts()?.Values?.ToList() ?? new List<PromptConfig>();
                
                LoadPromptsList();
                
                // Forcer le focus sur la fenêtre pour éviter le problème du double-clic
                this.Loaded += (s, e) => 
                {
                    this.Focus();
                    this.Focusable = true;
                };
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erreur lors de l'initialisation : {ex.Message}\n\nDétails : {ex.StackTrace}", 
                    "Erreur", MessageBoxButton.OK, MessageBoxImage.Error);
                _allPrompts = new List<PromptConfig>();
            }
        }
        
        private void LoadPromptsList(string? moduleFilter = null)
        {
            // Vérifier que le contrôle est initialisé
            if (PromptsListBox == null)
                return;
            
            var prompts = _allPrompts;
            
            // Filtrer par module si nécessaire
            if (!string.IsNullOrEmpty(moduleFilter))
            {
                prompts = prompts.Where(p => p.Module == moduleFilter).ToList();
            }
            
            PromptsListBox.ItemsSource = prompts;
            
            // Sélectionner le premier par défaut
            if (prompts.Count > 0)
            {
                PromptsListBox.SelectedIndex = 0;
            }
        }
        
        private void ModuleFilterCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Vérifier que les contrôles sont initialisés
            if (ModuleFilterCombo == null || PromptsListBox == null)
                return;
            
            if (ModuleFilterCombo.SelectedItem is not ComboBoxItem selectedItem)
                return;
            
            var content = selectedItem.Content.ToString();
            
            if (content == "Tous les modules")
            {
                LoadPromptsList();
            }
            else
            {
                LoadPromptsList(content);
            }
        }
        
        private void PromptsListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (PromptsListBox.SelectedItem is not PromptConfig prompt)
            {
                ClearPromptDetails();
                return;
            }
            
            _selectedPrompt = prompt;
            DisplayPromptDetails(prompt);
        }
        
        private void DisplayPromptDetails(PromptConfig prompt)
        {
            // Vérifier que les contrôles sont initialisés
            if (PromptNameLabel == null || PromptDescriptionLabel == null || 
                DefaultPromptTextBox == null || CustomPromptTextBox == null || 
                NoCustomPromptInfo == null)
                return;
            
            // Afficher les infos
            PromptNameLabel.Text = prompt.Name;
            PromptDescriptionLabel.Text = prompt.Description;
            
            // Afficher le prompt par défaut
            DefaultPromptTextBox.Text = prompt.DefaultPrompt;
            
            // Afficher le prompt personnalisé (ou le défaut si pas de custom)
            if (string.IsNullOrEmpty(prompt.CustomPrompt))
            {
                CustomPromptTextBox.Text = prompt.DefaultPrompt;
                NoCustomPromptInfo.Visibility = Visibility.Visible;
            }
            else
            {
                CustomPromptTextBox.Text = prompt.CustomPrompt;
                NoCustomPromptInfo.Visibility = Visibility.Collapsed;
            }
            
            // Mettre à jour les boutons
            UpdateButtonStates(prompt);
        }
        
        private void UpdateButtonStates(PromptConfig prompt)
        {
            // Vérifier que les contrôles sont initialisés
            if (ActivateButton == null || RestoreButton == null)
                return;
            
            bool hasCustom = !string.IsNullOrEmpty(prompt.CustomPrompt);
            
            // Bouton Activer/Désactiver
            if (hasCustom)
            {
                if (prompt.IsCustomActive)
                {
                    ActivateButton.Content = "✗ Désactiver";
                    ActivateButton.Background = new SolidColorBrush(Color.FromRgb(255, 193, 7)); // Orange
                }
                else
                {
                    ActivateButton.Content = "✓ Activer";
                    ActivateButton.Background = new SolidColorBrush(Color.FromRgb(0, 123, 255)); // Bleu
                }
                ActivateButton.IsEnabled = true;
            }
            else
            {
                ActivateButton.Content = "✓ Activer";
                ActivateButton.Background = new SolidColorBrush(Color.FromRgb(0, 123, 255));
                ActivateButton.IsEnabled = false;
            }
            
            // Bouton Restaurer (actif seulement si custom existe)
            RestoreButton.IsEnabled = hasCustom;
        }
        
        private void ClearPromptDetails()
        {
            // Vérifier que les contrôles sont initialisés
            if (PromptNameLabel == null || PromptDescriptionLabel == null || 
                DefaultPromptTextBox == null || CustomPromptTextBox == null || 
                NoCustomPromptInfo == null || SaveCustomButton == null ||
                ActivateButton == null || RestoreButton == null)
                return;
            
            PromptNameLabel.Text = string.Empty;
            PromptDescriptionLabel.Text = string.Empty;
            DefaultPromptTextBox.Text = string.Empty;
            CustomPromptTextBox.Text = string.Empty;
            NoCustomPromptInfo.Visibility = Visibility.Visible;
            
            SaveCustomButton.IsEnabled = false;
            ActivateButton.IsEnabled = false;
            RestoreButton.IsEnabled = false;
        }
        
        private void SaveCustomButton_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedPrompt == null)
            {
                MessageBox.Show("Veuillez sélectionner un prompt.", "Information",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            
            var customText = CustomPromptTextBox.Text.Trim();
            
            if (string.IsNullOrEmpty(customText))
            {
                MessageBox.Show("Le prompt personnalisé ne peut pas être vide.", "Erreur",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            
            // Confirmation si c'est la première fois
            if (string.IsNullOrEmpty(_selectedPrompt.CustomPrompt))
            {
                var result = MessageBox.Show(
                    $"Créer une version personnalisée de '{_selectedPrompt.Name}' ?\n\n" +
                    "Vous pourrez l'activer/désactiver à tout moment.",
                    "Confirmer",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question
                );
                
                if (result != MessageBoxResult.Yes)
                    return;
            }
            
            // Sauvegarder
            var (success, message) = _promptService.UpdateCustomPrompt(_selectedPrompt.Id, customText);
            
            if (success)
            {
                MessageBox.Show("✅ Prompt personnalisé sauvegardé avec succès.", "Succès",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                
                // Recharger
                _promptService.ReloadConfig();
                _allPrompts = _promptService.GetAllPrompts().Values.ToList();
                _selectedPrompt = _allPrompts.FirstOrDefault(p => p.Id == _selectedPrompt.Id);
                
                if (_selectedPrompt != null)
                {
                    DisplayPromptDetails(_selectedPrompt);
                    RefreshList();
                }
            }
            else
            {
                MessageBox.Show($"❌ {message}", "Erreur",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        
        private void ActivateButton_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedPrompt == null || string.IsNullOrEmpty(_selectedPrompt.CustomPrompt))
            {
                MessageBox.Show("Aucune version personnalisée à activer.", "Information",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            
            bool newState = !_selectedPrompt.IsCustomActive;
            
            // Confirmation si activation
            if (newState)
            {
                var result = MessageBox.Show(
                    $"Activer la version personnalisée de '{_selectedPrompt.Name}' ?\n\n" +
                    "Cette version sera utilisée à la place de la version par défaut pour toutes les futures interactions IA.",
                    "Confirmer l'activation",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question
                );
                
                if (result != MessageBoxResult.Yes)
                    return;
            }
            
            // Activer/Désactiver
            var (success, message) = _promptService.SetCustomPromptActive(_selectedPrompt.Id, newState);
            
            if (success)
            {
                var statusMsg = newState ? "activée" : "désactivée";
                MessageBox.Show($"✅ Version personnalisée {statusMsg}.", "Succès",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                
                // Recharger
                _promptService.ReloadConfig();
                _allPrompts = _promptService.GetAllPrompts().Values.ToList();
                _selectedPrompt = _allPrompts.FirstOrDefault(p => p.Id == _selectedPrompt.Id);
                
                if (_selectedPrompt != null)
                {
                    DisplayPromptDetails(_selectedPrompt);
                    RefreshList();
                }
            }
            else
            {
                MessageBox.Show($"❌ {message}", "Erreur",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        
        private void RestoreButton_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedPrompt == null)
            {
                MessageBox.Show("Veuillez sélectionner un prompt.", "Information",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            
            // Confirmation
            var result = MessageBox.Show(
                $"Restaurer le prompt par défaut de '{_selectedPrompt.Name}' ?\n\n" +
                "⚠️ Votre version personnalisée sera supprimée définitivement.",
                "Confirmer la restauration",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning
            );
            
            if (result != MessageBoxResult.Yes)
                return;
            
            // Restaurer
            var (success, message) = _promptService.RestoreDefault(_selectedPrompt.Id);
            
            if (success)
            {
                MessageBox.Show("✅ Prompt restauré par défaut.", "Succès",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                
                // Recharger
                _promptService.ReloadConfig();
                _allPrompts = _promptService.GetAllPrompts().Values.ToList();
                _selectedPrompt = _allPrompts.FirstOrDefault(p => p.Id == _selectedPrompt.Id);
                
                if (_selectedPrompt != null)
                {
                    DisplayPromptDetails(_selectedPrompt);
                    RefreshList();
                }
            }
            else
            {
                MessageBox.Show($"❌ {message}", "Erreur",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        
        private void RefreshList()
        {
            var selectedId = _selectedPrompt?.Id;
            
            // Récupérer le filtre actuel
            string? moduleFilter = null;
            if (ModuleFilterCombo.SelectedItem is ComboBoxItem selectedItem)
            {
                var content = selectedItem.Content.ToString();
                if (content != "Tous les modules")
                {
                    moduleFilter = content;
                }
            }
            
            // Recharger la liste
            LoadPromptsList(moduleFilter);
            
            // Re-sélectionner l'élément
            if (!string.IsNullOrEmpty(selectedId))
            {
                var item = _allPrompts.FirstOrDefault(p => p.Id == selectedId);
                if (item != null)
                {
                    PromptsListBox.SelectedItem = item;
                }
            }
        }
        
        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
