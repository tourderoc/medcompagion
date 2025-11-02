using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using MedCompanion.Dialogs;
using MedCompanion.Models;

namespace MedCompanion;

public partial class MainWindow : Window
{
    // ===== SECTION ORDONNANCES =====
    
    // Collez ICI les 5 méthodes coupées
     private void IDEOrdonnanceButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedPatient == null)
        {
            MessageBox.Show("Veuillez d'abord sélectionner un patient.", "Information",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        
        try
        {
            var metadata = _patientIndex.GetMetadata(_selectedPatient.Id);
            
            var dateNaissance = metadata?.DobFormatted ?? "";
            
            var dialog = new OrdonnanceIDEDialog(
                _selectedPatient.Nom,
                _selectedPatient.Prenom,
                dateNaissance
            );
            dialog.Owner = this;
            
            if (dialog.ShowDialog() == true && dialog.Result != null)
            {
                StatusTextBlock.Text = "⏳ Génération de l'ordonnance IDE...";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Blue);
                
                // Sauvegarder et exporter
                var (success, message, mdPath, docxPath) = _ordonnanceService.SaveOrdonnanceIDE(
                    _selectedPatient.NomComplet,
                    dialog.Result
                );
                
                if (success)
                {
                    // Recharger la liste
                    OrdonnanceViewModel.LoadOrdonnances(_selectedPatient.NomComplet);
                    
                    // Afficher preview
                    if (!string.IsNullOrEmpty(mdPath) && File.Exists(mdPath))
                    {
                        try
                        {
                            var markdown = File.ReadAllText(mdPath);
                            OrdonnancePreviewText.Document = MarkdownFlowDocumentConverter.MarkdownToFlowDocument(markdown);
                            
                            // Afficher bouton Ouvrir
                            ImprimerOrdonnanceButton.Visibility = Visibility.Visible;
                            ImprimerOrdonnanceButton.Tag = docxPath;
                        }
                        catch
                        {
                            OrdonnancePreviewText.Document = new FlowDocument();
                        }
                    }
                    
                    StatusTextBlock.Text = message;
                    StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
                    
                    // Proposer d'ouvrir le document
                    if (!string.IsNullOrEmpty(docxPath) && File.Exists(docxPath))
                    {
                        var result = MessageBox.Show(
                            "Ordonnance IDE générée avec succès !\n\nVoulez-vous ouvrir le document maintenant ?",
                            "Génération réussie",
                            MessageBoxButton.YesNo,
                            MessageBoxImage.Information
                        );
                        
                        if (result == MessageBoxResult.Yes)
                        {
                            var psi = new System.Diagnostics.ProcessStartInfo
                            {
                                FileName = docxPath,
                                UseShellExecute = true
                            };
                            System.Diagnostics.Process.Start(psi);
                        }
                    }
                }
                else
                {
                    MessageBox.Show(message, "Erreur", MessageBoxButton.OK, MessageBoxImage.Error);
                    StatusTextBlock.Text = "❌ Erreur génération ordonnance";
                    StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
                }
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Erreur : {ex.Message}", "Erreur",
                MessageBoxButton.OK, MessageBoxImage.Error);
            StatusTextBlock.Text = $"❌ Erreur: {ex.Message}";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
        }
    }
    
    /// <summary>
    /// Gère la sélection d'une ordonnance dans la liste
    /// </summary>
    private void OrdonnancesList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        SupprimerOrdonnanceButton.IsEnabled = OrdonnancesList.SelectedItem != null;
        
        if (OrdonnancesList.SelectedItem == null)
        {
            ImprimerOrdonnanceButton.Visibility = Visibility.Collapsed;
            OrdonnancePreviewText.Document = new FlowDocument();
            return;
        }
        
        // Utiliser un cast vers OrdonnanceItem pour accéder aux propriétés
        try
        {
            var ordonnanceItem = OrdonnancesList.SelectedItem as ViewModels.OrdonnanceItem;
            if (ordonnanceItem == null) return;
            
            var filePath = ordonnanceItem.MdPath;
            var docxPath = ordonnanceItem.DocxPath;
            
            if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
            {
                var extension = Path.GetExtension(filePath).ToLower();
                
                if (extension == ".md")
                {
                    // Cas normal : fichier .md
                    var markdown = File.ReadAllText(filePath);
                    OrdonnancePreviewText.Document = MarkdownFlowDocumentConverter.MarkdownToFlowDocument(markdown);
                }
                else if (extension == ".docx")
                {
                    // Cas orphelin : fichier .docx uniquement
                    var doc = new FlowDocument();
                    var para = new Paragraph(new Run("📄 Ordonnance IDE (fichier DOCX uniquement)\n\n" +
                        "Cette ordonnance n'a pas de version Markdown.\n" +
                        "Double-cliquez pour ouvrir le document."))
                    {
                        FontSize = 14,
                        Foreground = new SolidColorBrush(Color.FromRgb(52, 73, 94))
                    };
                    doc.Blocks.Add(para);
                    OrdonnancePreviewText.Document = doc;
                    
                    // Pour les orphelins, docxPath est le même que filePath
                    docxPath = filePath;
                }
                
                // Afficher bouton Ouvrir si DOCX existe
                if (!string.IsNullOrEmpty(docxPath) && File.Exists(docxPath))
                {
                    ImprimerOrdonnanceButton.Visibility = Visibility.Visible;
                    ImprimerOrdonnanceButton.Tag = docxPath;
                }
                else
                {
                    ImprimerOrdonnanceButton.Visibility = Visibility.Collapsed;
                }
            }
            else
            {
                OrdonnancePreviewText.Document = new FlowDocument();
                ImprimerOrdonnanceButton.Visibility = Visibility.Collapsed;
            }
        }
        catch (Exception ex)
        {
            var errorDoc = new FlowDocument();
            var errorPara = new Paragraph(new Run($"❌ Erreur lors de l'affichage :\n{ex.Message}"))
            {
                Foreground = new SolidColorBrush(Colors.Red)
            };
            errorDoc.Blocks.Add(errorPara);
            OrdonnancePreviewText.Document = errorDoc;
            ImprimerOrdonnanceButton.Visibility = Visibility.Collapsed;
        }
    }
    
    /// <summary>
    /// Double-clic pour ouvrir l'ordonnance dans le programme par défaut
    /// </summary>
    private void OrdonnancesList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (OrdonnancesList.SelectedItem == null)
            return;
        
        // Utiliser un cast vers OrdonnanceItem pour accéder aux propriétés
        try
        {
            var ordonnanceItem = OrdonnancesList.SelectedItem as ViewModels.OrdonnanceItem;
            if (ordonnanceItem == null) return;
            
            var docxPath = ordonnanceItem.DocxPath;
            
            if (!string.IsNullOrEmpty(docxPath) && File.Exists(docxPath))
            {
                var psi = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = docxPath,
                    UseShellExecute = true
                };
                System.Diagnostics.Process.Start(psi);
                
                StatusTextBlock.Text = "📄 Ordonnance ouverte";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
            }
            else
            {
                MessageBox.Show("Fichier DOCX introuvable.", "Erreur",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Erreur lors de l'ouverture : {ex.Message}", "Erreur",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
    
    /// <summary>
    /// Supprime une ordonnance sélectionnée
    /// </summary>
    private void SupprimerOrdonnanceButton_Click(object sender, RoutedEventArgs e)
    {
        if (OrdonnancesList.SelectedItem == null)
        {
            MessageBox.Show("Veuillez sélectionner une ordonnance à supprimer.", "Information",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        // Utiliser un cast vers OrdonnanceItem pour accéder aux propriétés
        var ordonnanceItem = OrdonnancesList.SelectedItem as ViewModels.OrdonnanceItem;
        if (ordonnanceItem == null)
        {
            MessageBox.Show("Erreur : impossible de récupérer les informations de l'ordonnance.", "Erreur",
                MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        var mdPath = ordonnanceItem.MdPath;
        
        if (string.IsNullOrEmpty(mdPath))
        {
            MessageBox.Show("Erreur : chemin de fichier invalide.", "Erreur",
                MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        var result = MessageBox.Show(
            $"Êtes-vous sûr de vouloir supprimer cette ordonnance ?\n\n{Path.GetFileName(mdPath)}",
            "Confirmer la suppression",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning
        );

        if (result == MessageBoxResult.Yes)
        {
            try
            {
                var (success, message) = _ordonnanceService.DeleteOrdonnance(mdPath);

                if (success)
                {
                    // Recharger la liste
                    OrdonnanceViewModel.LoadOrdonnances(_selectedPatient.NomComplet);

                    // Reset preview
                    OrdonnancePreviewText.Document = new FlowDocument();
                    ImprimerOrdonnanceButton.Visibility = Visibility.Collapsed;

                    MessageBox.Show(message, "Succès", MessageBoxButton.OK, MessageBoxImage.Information);
                    StatusTextBlock.Text = message;
                    StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
                }
                else
                {
                    MessageBox.Show(message, "Erreur", MessageBoxButton.OK, MessageBoxImage.Error);
                    StatusTextBlock.Text = $"❌ {message}";
                    StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erreur inattendue lors de la suppression :\n\n{ex.Message}", 
                    "Erreur", MessageBoxButton.OK, MessageBoxImage.Error);
                StatusTextBlock.Text = $"❌ Erreur: {ex.Message}";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
            }
        }
    }
    
    /// <summary>
    /// Ouvre le document DOCX de l'ordonnance
    /// </summary>
    private void ImprimerOrdonnanceButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.Tag is string docxPath && File.Exists(docxPath))
        {
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = docxPath,
                    UseShellExecute = true
                };
                System.Diagnostics.Process.Start(psi);
                
                StatusTextBlock.Text = "📄 Ordonnance ouverte";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erreur ouverture : {ex.Message}", "Erreur",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
