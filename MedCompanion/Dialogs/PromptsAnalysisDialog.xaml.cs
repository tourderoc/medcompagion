using System;
using System.Windows;
using MedCompanion.Services;
using MedCompanion.ViewModels;

namespace MedCompanion.Dialogs
{
    public partial class PromptsAnalysisDialog : Window
    {
        public PromptsAnalysisDialog()
        {
            InitializeComponent();
            
            try
            {
                var promptService = new PromptConfigService();
                var viewModel = new PromptsAnalysisViewModel(promptService);
                
                // Connecter l'événement RequestClose pour fermer la fenêtre
                viewModel.RequestClose += () => Close();
                
                // Définir le DataContext
                DataContext = viewModel;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erreur lors de l'initialisation : {ex.Message}\n\nDétails : {ex.StackTrace}", 
                    "Erreur", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
