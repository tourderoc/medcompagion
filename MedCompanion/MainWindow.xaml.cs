using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using MedCompanion.Models;
using MedCompanion.Services;
using MedCompanion.Dialogs;

namespace MedCompanion;

public partial class MainWindow : Window
{
    private readonly OpenAIService _openAIService;
    private readonly StorageService _storageService;
    private readonly ContextLoader _contextLoader;
    private readonly ParsingService _parsingService;
    private readonly PatientIndexService _patientIndex;
    private readonly LetterService _letterService;
    
    private PatientIndexEntry? _selectedPatient;
    private List<PatientIndexEntry> _currentSuggestions = new();
    private int _selectedSuggestionIndex = -1;
    private string? _currentEditingFilePath;
    private string? _currentDraftFilePath;
    private bool _isCurrentContentLetter = false;

    public MainWindow()
    {
        InitializeComponent();
        
        _openAIService = new OpenAIService();
        _storageService = new StorageService();
        _contextLoader = new ContextLoader(_storageService);
        _parsingService = new ParsingService();
        _patientIndex = new PatientIndexService();
        _letterService = new LetterService(_openAIService, _contextLoader, _storageService);
        
        // Vérifier la clé API
        if (!_openAIService.IsApiKeyConfigured())
        {
            StatusTextBlock.Text = "⚠️ Clé API OpenAI non configurée. Définissez OPENAI_API_KEY.";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
        }
        
        // Initialiser l'index patient
        InitializePatientIndex();
        
        // Wire events
        WireSearchEvents();
    }

    // ===== INITIALISATION =====
    
    private async void InitializePatientIndex()
    {
        StatusTextBlock.Text = "⏳ Chargement de l'index patients...";
        StatusTextBlock.Foreground = new SolidColorBrush(Colors.Blue);
        
        await _patientIndex.ScanAsync();
        _patientIndex.StartWatching();
        
        StatusTextBlock.Text = "✓ Prêt";
        StatusTextBlock.Foreground = new SolidColorBrush(Colors.Gray);
    }

    private void WireSearchEvents()
    {
        SearchBox.TextChanged += SearchBox_TextChanged;
        SearchBox.KeyDown += SearchBox_KeyDown;
        SearchBox.GotFocus += SearchBox_GotFocus;
        SearchBox.LostFocus += SearchBox_LostFocus;
        
        SuggestList.SelectionChanged += SuggestList_SelectionChanged;
        SuggestList.MouseDoubleClick += SuggestList_MouseDoubleClick;
        SuggestList.KeyDown += SuggestList_KeyDown;
        
        ValidateBtn.Click += ValidateBtn_Click;
        OpenPatientFolderBtn.Click += OpenPatientFolderBtn_Click;
        
        NotesList.SelectionChanged += NotesList_SelectionChanged;
        DraftLettersList.SelectionChanged += DraftLettersList_SelectionChanged;
        ValidatedLettersList.SelectionChanged += ValidatedLettersList_SelectionChanged;
        StructuredNoteText.TextChanged += StructuredNoteText_TextChanged;
        
        ChatInput.KeyDown += ChatInput_KeyDown;
        ChatSendBtn.Click += ChatSendBtn_Click;
        
        LetterEditText.TextChanged += LetterEditText_TextChanged;
        ModifierLetterButton.Click += ModifierLetterButton_Click;
        SupprimerLetterButton.Click += SupprimerLetterButton_Click;
        SauvegarderLetterButton.Click += SauvegarderLetterButton_Click;
    }
    
    private void StructuredNoteText_TextChanged(object sender, TextChangedEventArgs e)
    {
        // Activer le bouton de sauvegarde si le texte n'est pas vide ET en mode édition
        if (!StructuredNoteText.IsReadOnly && !string.IsNullOrWhiteSpace(StructuredNoteText.Text))
        {
            ValiderSauvegarderButton.IsEnabled = true;
        }
    }
    
    private void ModifierNoteButton_Click(object sender, RoutedEventArgs e)
    {
        // Passer en mode édition
        StructuredNoteText.IsReadOnly = false;
        StructuredNoteText.Background = new SolidColorBrush(Colors.White);
        
        // Masquer boutons Modifier/Supprimer, afficher bouton Sauvegarder
        ModifierNoteButton.Visibility = Visibility.Collapsed;
        SupprimerNoteButton.Visibility = Visibility.Collapsed;
        ValiderSauvegarderButton.IsEnabled = true;
        
        // Focus sur la zone
        StructuredNoteText.Focus();
        
        StatusTextBlock.Text = "✏️ Mode édition activé";
        StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
    }
    
    private void SupprimerNoteButton_Click(object sender, RoutedEventArgs e)
    {
        if (_currentEditingFilePath == null)
        {
            StatusTextBlock.Text = "⚠️ Aucune note sélectionnée";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
            return;
        }
        
        // Confirmation de suppression
        var result = MessageBox.Show(
            $"Êtes-vous sûr de vouloir supprimer cette note ?\n\n{Path.GetFileName(_currentEditingFilePath)}",
            "Confirmer la suppression",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning
        );
        
        if (result == MessageBoxResult.Yes)
        {
            try
            {
                var (success, message) = _storageService.DeleteStructuredNote(_currentEditingFilePath);
                
                if (success)
                {
                    // Réinitialiser l'interface
                    _currentEditingFilePath = null;
                    StructuredNoteText.Text = string.Empty;
                    StructuredNoteText.IsReadOnly = true;
                    StructuredNoteText.Background = new SolidColorBrush(Color.FromRgb(250, 250, 250));
                    
                    // Masquer boutons
                    ModifierNoteButton.Visibility = Visibility.Collapsed;
                    SupprimerNoteButton.Visibility = Visibility.Collapsed;
                    ValiderSauvegarderButton.IsEnabled = false;
                    
                    StatusTextBlock.Text = message;
                    StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
                    
                    // Recharger liste notes
                    RefreshNotesList();
                }
                else
                {
                    StatusTextBlock.Text = $"❌ {message}";
                    StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
                }
            }
            catch (Exception ex)
            {
                StatusTextBlock.Text = $"❌ {ex.Message}";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
            }
        }
    }

    // ===== RECHERCHE PATIENT =====
    
    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        var query = SearchBox.Text;
        
        // Gérer placeholder
        if (string.IsNullOrEmpty(query))
        {
            SearchPlaceholder.Visibility = Visibility.Visible;
            SuggestPopup.IsOpen = false;
            ValidateBtn.IsEnabled = false;
            return;
        }
        
        SearchPlaceholder.Visibility = Visibility.Collapsed;
        
        // Rechercher après 3 caractères
        if (query.Length < 3)
        {
            SuggestPopup.IsOpen = false;
            ValidateBtn.IsEnabled = false;
            return;
        }
        
        // Rechercher
        _currentSuggestions = _patientIndex.Search(query, 10);
        
        // Préparer les items
        var items = new List<object>();
        
        if (_currentSuggestions.Count == 0)
        {
            items.Add(new { 
                IsCreateItem = true, 
                DisplayText = $"➕ Créer \"{query}\"",
                Query = query 
            });
        }
        else
        {
            foreach (var patient in _currentSuggestions)
            {
                items.Add(new { 
                    IsCreateItem = false, 
                    DisplayText = patient.DisplayLabel,
                    Patient = patient 
                });
            }
        }
        
        SuggestList.ItemsSource = items;
        SuggestList.DisplayMemberPath = "DisplayText";
        SuggestPopup.IsOpen = true;
        _selectedSuggestionIndex = -1;
    }

    private void SearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (!SuggestPopup.IsOpen)
            return;
            
        switch (e.Key)
        {
            case Key.Down:
                if (_selectedSuggestionIndex < SuggestList.Items.Count - 1)
                {
                    _selectedSuggestionIndex++;
                    SuggestList.SelectedIndex = _selectedSuggestionIndex;
                    SuggestList.ScrollIntoView(SuggestList.SelectedItem);
                }
                e.Handled = true;
                break;
                
            case Key.Up:
                if (_selectedSuggestionIndex > 0)
                {
                    _selectedSuggestionIndex--;
                    SuggestList.SelectedIndex = _selectedSuggestionIndex;
                    SuggestList.ScrollIntoView(SuggestList.SelectedItem);
                }
                e.Handled = true;
                break;
                
            case Key.Enter:
                if (_selectedSuggestionIndex >= 0 && SuggestList.SelectedItem != null)
                {
                    HandleSuggestionSelection(SuggestList.SelectedItem);
                }
                e.Handled = true;
                break;
                
            case Key.Escape:
                SuggestPopup.IsOpen = false;
                e.Handled = true;
                break;
        }
    }

    private void SearchBox_GotFocus(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(SearchBox.Text))
        {
            SearchPlaceholder.Visibility = Visibility.Collapsed;
        }
    }

    private void SearchBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(SearchBox.Text))
        {
            SearchPlaceholder.Visibility = Visibility.Visible;
        }
    }

    private void SuggestList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SuggestList.SelectedItem != null)
        {
            ValidateBtn.IsEnabled = true;
            _selectedSuggestionIndex = SuggestList.SelectedIndex;
        }
    }

    private void SuggestList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (SuggestList.SelectedItem != null)
        {
            HandleSuggestionSelection(SuggestList.SelectedItem);
        }
    }

    private void SuggestList_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && SuggestList.SelectedItem != null)
        {
            HandleSuggestionSelection(SuggestList.SelectedItem);
            e.Handled = true;
        }
    }

    private void ValidateBtn_Click(object sender, RoutedEventArgs e)
    {
        if (SuggestList.SelectedItem != null)
        {
            HandleSuggestionSelection(SuggestList.SelectedItem);
        }
    }

    private void HandleSuggestionSelection(object item)
    {
        var itemType = item.GetType();
        var isCreateProp = itemType.GetProperty("IsCreateItem");
        var isCreate = (bool)isCreateProp!.GetValue(item)!;
        
        if (isCreate)
        {
            // Ouvrir dialog de création
            var queryProp = itemType.GetProperty("Query");
            var query = (string)queryProp!.GetValue(item)!;
            
            // Essayer de parser avec Doctolib
            var parseResult = _parsingService.ParseDoctolibBlock(query);
            
            CreatePatientDialog dialog;
            if (parseResult.Success && !string.IsNullOrEmpty(parseResult.Prenom) && !string.IsNullOrEmpty(parseResult.Nom))
            {
                dialog = new CreatePatientDialog(
                    parseResult.Prenom, 
                    parseResult.Nom, 
                    parseResult.Dob, 
                    parseResult.Sex
                );
                
                // Si texte restant, le mettre dans note brute
                if (!string.IsNullOrEmpty(parseResult.RemainingText))
                {
                    RawNoteText.Text = parseResult.RemainingText;
                }
            }
            else
            {
                // Parser simple "Prénom Nom"
                var (prenom, nom) = _parsingService.ParseSimpleFormat(query);
                dialog = new CreatePatientDialog();
                if (prenom != null) dialog.PrenomTextBox.Text = prenom;
                if (nom != null) dialog.NomTextBox.Text = nom;
            }
            
            dialog.Owner = this;
            if (dialog.ShowDialog() == true && dialog.Result != null)
            {
                var (success, message, id, path) = _patientIndex.Upsert(dialog.Result);
                
                if (success && id != null && path != null)
                {
                    // Créer PatientIndexEntry directement et charger immédiatement
                    var newPatient = new PatientIndexEntry
                    {
                        Id = id,
                        Prenom = dialog.Result.Prenom,
                        Nom = dialog.Result.Nom,
                        Dob = dialog.Result.Dob,
                        Sexe = dialog.Result.Sexe,
                        DirectoryPath = path
                    };
                    
                    // Charger le dossier immédiatement
                    LoadPatientAsync(newPatient);
                }
                else
                {
                    StatusTextBlock.Text = $"❌ {message}";
                    StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
                }
            }
        }
        else
        {
            // Patient existant
            var patientProp = itemType.GetProperty("Patient");
            var patient = (PatientIndexEntry)patientProp!.GetValue(item)!;
            LoadPatientAsync(patient);
        }
        
        SuggestPopup.IsOpen = false;
    }

    // ===== CHARGEMENT PATIENT =====
    
    private void LoadPatientAsync(PatientIndexEntry patient)
    {
        // Réinitialiser l'interface pour le nouveau patient
        ResetPatientUI();
        
        _selectedPatient = patient;
        
        // Afficher carte
        PatientCardPanel.Visibility = Visibility.Visible;
        
        var metadata = _patientIndex.GetMetadata(patient.Id);
        if (metadata != null)
        {
            RenderPatientCard(metadata);
        }
        else
        {
            PatientNameLabel.Text = $"{patient.Nom} {patient.Prenom}";
            PatientAgeLabel.Text = patient.Age.HasValue ? $"{patient.Age} ans" : "";
            PatientDobLabel.Text = !string.IsNullOrEmpty(patient.DobFormatted) ? $"Né(e) le {patient.DobFormatted}" : "";
            PatientSexLabel.Text = patient.Sexe == "H" ? "Homme" : patient.Sexe == "F" ? "Femme" : "";
        }
        
        // Charger notes et courriers
        RefreshNotesList();
        RefreshLettersList();
        
        // Clear search et fermer popup
        SearchBox.Text = "";
        SearchPlaceholder.Visibility = Visibility.Visible;
        ValidateBtn.IsEnabled = false;
        SuggestPopup.IsOpen = false;
        
        // Placer le focus sur la zone de note brute pour commencer à travailler
        RawNoteText.Focus();
        
        StatusTextBlock.Text = $"✓ Dossier chargé: {patient.NomComplet}";
        StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
    }

    private void ResetPatientUI()
    {
        // Réinitialiser le fichier en cours d'édition
        _currentEditingFilePath = null;
        
        // Vider les champs de texte
        RawNoteText.Text = string.Empty;
        StructuredNoteText.Text = string.Empty;
        ChatInput.Text = string.Empty;
        
        // Vider le chat
        ChatList.Children.Clear();
        
        // Vider la liste des notes
        NotesList.ItemsSource = null;
        
        // Réinitialiser les boutons
        ModifierNoteButton.Visibility = Visibility.Collapsed;
        SupprimerNoteButton.Visibility = Visibility.Collapsed;
        ValiderSauvegarderButton.IsEnabled = false;
        
        // Remettre zone structurée en readonly
        StructuredNoteText.IsReadOnly = true;
        StructuredNoteText.Background = new SolidColorBrush(Color.FromRgb(250, 250, 250));
        
        // Message de bienvenue dans le chat pour le nouveau patient
        AddChatMessage("Système", "💬 Nouvelle conversation démarrée. Posez vos questions sur ce patient.", Colors.Gray);
    }

    private void RenderPatientCard(PatientMetadata metadata)
    {
        PatientNameLabel.Text = $"{metadata.Nom} {metadata.Prenom}";
        
        if (metadata.Age.HasValue)
            PatientAgeLabel.Text = $"{metadata.Age} ans";
        else
            PatientAgeLabel.Text = "";
            
        if (!string.IsNullOrEmpty(metadata.DobFormatted))
            PatientDobLabel.Text = $"Né(e) le {metadata.DobFormatted}";
        else
            PatientDobLabel.Text = "";
            
        if (!string.IsNullOrEmpty(metadata.Sexe))
            PatientSexLabel.Text = metadata.Sexe == "H" ? "Homme" : "Femme";
        else
            PatientSexLabel.Text = "";
    }

    private void RefreshNotesList()
    {
        if (_selectedPatient == null)
        {
            NotesList.ItemsSource = null;
            return;
        }
        
        var notes = _patientIndex.GetPatientNotes(_selectedPatient.Id);
        
        var noteItems = notes.Select(n => new {
            DateLabel = n.date.ToString("dd/MM/yyyy HH:mm"),
            Preview = n.preview,
            FilePath = n.filePath
        }).ToList();
        
        NotesList.ItemsSource = noteItems;
    }

    private void NotesList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (NotesList.SelectedItem != null)
        {
            var item = NotesList.SelectedItem;
            var filePathProp = item.GetType().GetProperty("FilePath");
            var filePath = (string)filePathProp!.GetValue(item)!;
            
            try
            {
                var content = File.ReadAllText(filePath);
                
                // Stocker le fichier en cours d'édition
                _currentEditingFilePath = filePath;
                
                // Charger en mode lecture seule
                StructuredNoteText.IsReadOnly = true;
                StructuredNoteText.Background = new SolidColorBrush(Color.FromRgb(250, 250, 250));
                StructuredNoteText.Text = content;
                
                // Afficher boutons Modifier et Supprimer
                ModifierNoteButton.Visibility = Visibility.Visible;
                SupprimerNoteButton.Visibility = Visibility.Visible;
                ValiderSauvegarderButton.IsEnabled = false;
                
                StatusTextBlock.Text = "📄 Note chargée (lecture seule)";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Blue);
            }
            catch (Exception ex)
            {
                StatusTextBlock.Text = $"❌ Erreur lecture: {ex.Message}";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
            }
        }
    }

    private void OpenPatientFolderBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedPatient != null)
        {
            try
            {
                System.Diagnostics.Process.Start("explorer.exe", _selectedPatient.DirectoryPath);
                StatusTextBlock.Text = "📁 Dossier ouvert";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Blue);
            }
            catch (Exception ex)
            {
                StatusTextBlock.Text = $"❌ {ex.Message}";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
            }
        }
    }

    // ===== ACTIONS NOTES =====
    
    private async void StructurerButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedPatient == null)
        {
            StatusTextBlock.Text = "⚠️ Veuillez d'abord sélectionner un patient.";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
            return;
        }

        if (string.IsNullOrWhiteSpace(RawNoteText.Text))
        {
            StatusTextBlock.Text = "⚠️ Veuillez saisir une note brute.";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
            return;
        }

        StructurerButton.IsEnabled = false;
        StatusTextBlock.Text = "⏳ Structuration en cours...";
        StatusTextBlock.Foreground = new SolidColorBrush(Colors.Blue);
        StructuredNoteText.Text = string.Empty;

        try
        {
            var (success, result) = await _openAIService.StructurerNoteAsync(
                _selectedPatient.NomComplet,
                RawNoteText.Text.Trim()
            );

            if (success)
            {
                // Réinitialiser le fichier en cours (nouvelle note)
                _currentEditingFilePath = null;
                
                // Nouvelle note structurée → Mode édition direct
                StructuredNoteText.IsReadOnly = false;
                StructuredNoteText.Background = new SolidColorBrush(Colors.White);
                StructuredNoteText.Text = result;
                
                // Masquer bouton Modifier, activer bouton Sauvegarder
                ModifierNoteButton.Visibility = Visibility.Collapsed;
                ValiderSauvegarderButton.IsEnabled = true;
                
                StatusTextBlock.Text = "✓ Note structurée avec succès";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
            }
            else
            {
                StatusTextBlock.Text = $"❌ {result}";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
            }
        }
        catch (Exception ex)
        {
            StatusTextBlock.Text = $"❌ {ex.Message}";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
        }
        finally
        {
            StructurerButton.IsEnabled = true;
        }
    }

    private void ValiderSauvegarderButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedPatient == null)
        {
            StatusTextBlock.Text = "⚠️ Patient requis.";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
            return;
        }

        if (string.IsNullOrWhiteSpace(StructuredNoteText.Text))
        {
            StatusTextBlock.Text = "⚠️ Aucune note structurée à sauvegarder.";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
            return;
        }

        try
        {
            bool success;
            string message;
            
            // Si on édite un fichier existant → Écraser
            if (_currentEditingFilePath != null)
            {
                (success, message) = _storageService.UpdateStructuredNote(
                    _currentEditingFilePath,
                    StructuredNoteText.Text
                );
                
                // Garder le même fichier en édition
                // _currentEditingFilePath reste inchangé
            }
            else
            {
                // Sinon → Créer un nouveau fichier
                string? filePath;
                
                // Si c'est un courrier → Utiliser LetterService.SaveDraft
                if (_isCurrentContentLetter)
                {
                    (success, message, filePath) = _letterService.SaveDraft(
                        _selectedPatient.NomComplet,
                        StructuredNoteText.Text
                    );
                    _isCurrentContentLetter = false; // Réinitialiser le flag
                }
                else
                {
                    // Note normale → Utiliser StorageService
                    (success, message, filePath) = _storageService.SaveStructuredNote(
                        _selectedPatient.NomComplet,
                        StructuredNoteText.Text
                    );
                }
                
                // Stocker le nouveau fichier pour futures éditions
                if (success && filePath != null)
                {
                    _currentEditingFilePath = filePath;
                }
            }

            if (success)
            {
                // Si c'est un courrier brouillon → Le finaliser automatiquement
                bool isLetter = _currentEditingFilePath != null && _currentEditingFilePath.Contains("\\courriers\\");
                
                if (isLetter && _currentEditingFilePath != null)
                {
                    var (validateSuccess, validateMessage) = _letterService.ValidateLetter(_currentEditingFilePath);
                    if (validateSuccess)
                    {
                        message = "✅ Courrier sauvegardé et finalisé";
                    }
                }
                
                // Après sauvegarde → Retour en mode lecture seule
                StructuredNoteText.IsReadOnly = true;
                StructuredNoteText.Background = new SolidColorBrush(Color.FromRgb(250, 250, 250));
                
                // Afficher boutons Modifier/Supprimer, désactiver bouton Sauvegarder
                ModifierNoteButton.Visibility = Visibility.Visible;
                SupprimerNoteButton.Visibility = Visibility.Visible;
                ValiderSauvegarderButton.IsEnabled = false;
                
                StatusTextBlock.Text = message;
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
                
                // Recharger listes notes ET courriers
                RefreshNotesList();
                RefreshLettersList();
            }
            else
            {
                StatusTextBlock.Text = $"❌ {message}";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
            }
        }
        catch (Exception ex)
        {
            StatusTextBlock.Text = $"❌ {ex.Message}";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
        }
    }

    // ===== CHAT IA =====
    
    private void ChatInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
        {
            ChatSendBtn_Click(sender, e);
            e.Handled = true;
        }
    }

    private async void ChatSendBtn_Click(object sender, RoutedEventArgs e)
    {
        var question = ChatInput.Text.Trim();
        
        if (string.IsNullOrWhiteSpace(question))
        {
            StatusTextBlock.Text = "⚠️ Veuillez saisir une question.";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
            return;
        }

        if (_selectedPatient == null)
        {
            StatusTextBlock.Text = "⚠️ Veuillez d'abord sélectionner un patient.";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
            return;
        }

        try
        {
            AddChatMessage("Vous", question, Colors.DarkBlue);
            ChatInput.Text = string.Empty;

            ChatSendBtn.IsEnabled = false;
            
            // Détecter si c'est une demande de courrier
            if (_letterService.IsLetterIntent(question))
            {
                StatusTextBlock.Text = "⏳ Génération du courrier...";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Blue);
                
                var (success, markdown, error) = await _letterService.GenerateLetterAsync(_selectedPatient.NomComplet, question);
                
                if (success)
                {
                    // Afficher le brouillon dans la zone structurée (éditable)
                    StructuredNoteText.IsReadOnly = false;
                    StructuredNoteText.Background = new SolidColorBrush(Colors.White);
                    StructuredNoteText.Text = markdown;
                    
                    // Réinitialiser _currentEditingFilePath (nouveau brouillon)
                    _currentEditingFilePath = null;
                    _currentDraftFilePath = null;
                    
                    // MARQUER COMME COURRIER
                    _isCurrentContentLetter = true;
                    
                    // Activer bouton sauvegarder
                    ModifierNoteButton.Visibility = Visibility.Collapsed;
                    SupprimerNoteButton.Visibility = Visibility.Collapsed;
                    ValiderSauvegarderButton.IsEnabled = true;
                    
                    AddChatMessage("IA", "📄 Brouillon de courrier généré. Vous pouvez le modifier puis sauvegarder.", Colors.Purple);
                    StatusTextBlock.Text = "✓ Brouillon généré - Modifier puis sauvegarder";
                    StatusTextBlock.Foreground = new SolidColorBrush(Colors.Purple);
                }
                else
                {
                    AddChatMessage("Erreur", $"❌ {error}", Colors.Red);
                    StatusTextBlock.Text = $"❌ {error}";
                    StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
                }
            }
            else
            {
                // Chat normal
                StatusTextBlock.Text = "⏳ L'IA réfléchit...";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Blue);

                var (hasContext, contextText, contextInfo) = _contextLoader.GetContextBundle(
                    _selectedPatient.NomComplet,
                    string.IsNullOrWhiteSpace(StructuredNoteText.Text) ? null : StructuredNoteText.Text
                );

                string contexte = hasContext ? contextText : string.Empty;

                if (!hasContext)
                {
                    AddChatMessage("Système", "⚠️ Aucune note disponible. L'IA répondra sans contexte patient.", Colors.Gray);
                }

                var (success, result) = await _openAIService.ChatAvecContexteAsync(contexte, question);

                if (success)
                {
                    var reponse = result;
                    if (hasContext)
                    {
                        reponse += $"\n\n━━━━━━━━━━━━━━━━━━━━━━━━━\n📎 Contexte : {contextInfo}";
                    }
                    
                    AddChatMessage("IA", reponse, Colors.DarkGreen);
                    StatusTextBlock.Text = "✓ Réponse reçue";
                    StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
                }
                else
                {
                    AddChatMessage("Erreur", result, Colors.Red);
                    StatusTextBlock.Text = $"❌ {result}";
                    StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
                }
            }
        }
        catch (Exception ex)
        {
            StatusTextBlock.Text = $"❌ {ex.Message}";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
        }
        finally
        {
            ChatSendBtn.IsEnabled = true;
        }
    }

    // ===== COURRIERS =====
    
    private void DraftLettersList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DraftLettersList.SelectedItem != null)
        {
            var letterInfo = (LetterInfo)DraftLettersList.SelectedItem;
            
            try
            {
                var content = File.ReadAllText(letterInfo.FilePath);
                
                // Stocker le fichier en cours d'édition
                _currentEditingFilePath = letterInfo.FilePath;
                _currentDraftFilePath = letterInfo.FilePath;
                
                // Basculer vers l'onglet Courriers
                AssistantTabControl.SelectedIndex = 1;
                
                // Charger dans la zone dédiée courrier en mode édition
                LetterEditText.IsReadOnly = false;
                LetterEditText.Background = new SolidColorBrush(Colors.White);
                LetterEditText.Text = content;
                
                // Masquer Modifier/Supprimer, activer Sauvegarder
                ModifierLetterButton.Visibility = Visibility.Collapsed;
                SupprimerLetterButton.Visibility = Visibility.Collapsed;
                SauvegarderLetterButton.IsEnabled = true;
                
                StatusTextBlock.Text = $"📝 Brouillon chargé: {letterInfo.Title}";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
            }
            catch (Exception ex)
            {
                StatusTextBlock.Text = $"❌ Erreur lecture: {ex.Message}";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
            }
        }
    }
    
    private void ValidatedLettersList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ValidatedLettersList.SelectedItem != null)
        {
            var letterInfo = (LetterInfo)ValidatedLettersList.SelectedItem;
            
            try
            {
                // Ouvrir le fichier avec l'application par défaut
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = letterInfo.FilePath,
                    UseShellExecute = true
                });
                
                StatusTextBlock.Text = $"✅ Ouverture de: {letterInfo.Title}";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
            }
            catch (Exception ex)
            {
                StatusTextBlock.Text = $"❌ Erreur ouverture: {ex.Message}";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
            }
        }
    }
    
    private void RefreshLettersList()
    {
        if (_selectedPatient == null)
        {
            DraftLettersList.ItemsSource = null;
            ValidatedLettersList.ItemsSource = null;
            return;
        }
        
        var (drafts, validated) = _letterService.GetLetters(_selectedPatient.NomComplet);
        
        DraftLettersList.ItemsSource = drafts;
        ValidatedLettersList.ItemsSource = validated;
    }
    
    // ===== HANDLERS COURRIERS DÉDIÉS =====
    
    private void LetterEditText_TextChanged(object sender, TextChangedEventArgs e)
    {
        // Activer sauvegarde si texte modifié en mode édition
        if (!LetterEditText.IsReadOnly && !string.IsNullOrWhiteSpace(LetterEditText.Text))
        {
            SauvegarderLetterButton.IsEnabled = true;
        }
    }
    
    private void ModifierLetterButton_Click(object sender, RoutedEventArgs e)
    {
        // Passer en mode édition
        LetterEditText.IsReadOnly = false;
        LetterEditText.Background = new SolidColorBrush(Colors.White);
        
        // Masquer Modifier/Supprimer, activer Sauvegarder
        ModifierLetterButton.Visibility = Visibility.Collapsed;
        SupprimerLetterButton.Visibility = Visibility.Collapsed;
        SauvegarderLetterButton.IsEnabled = true;
        
        LetterEditText.Focus();
        
        StatusTextBlock.Text = "✏️ Édition courrier activée";
        StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
    }
    
    private void SupprimerLetterButton_Click(object sender, RoutedEventArgs e)
    {
        if (_currentEditingFilePath == null)
        {
            StatusTextBlock.Text = "⚠️ Aucun courrier sélectionné";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
            return;
        }
        
        var result = MessageBox.Show(
            $"Êtes-vous sûr de vouloir supprimer ce courrier ?\n\n{Path.GetFileName(_currentEditingFilePath)}",
            "Confirmer la suppression",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning
        );
        
        if (result == MessageBoxResult.Yes)
        {
            try
            {
                File.Delete(_currentEditingFilePath);
                
                // Réinitialiser interface courrier
                _currentEditingFilePath = null;
                LetterEditText.Text = string.Empty;
                LetterEditText.IsReadOnly = true;
                LetterEditText.Background = new SolidColorBrush(Color.FromRgb(250, 250, 250));
                
                ModifierLetterButton.Visibility = Visibility.Collapsed;
                SupprimerLetterButton.Visibility = Visibility.Collapsed;
                SauvegarderLetterButton.IsEnabled = false;
                
                StatusTextBlock.Text = "✅ Courrier supprimé";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
                
                RefreshLettersList();
            }
            catch (Exception ex)
            {
                StatusTextBlock.Text = $"❌ Erreur: {ex.Message}";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
            }
        }
    }
    
    private void SauvegarderLetterButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedPatient == null || string.IsNullOrWhiteSpace(LetterEditText.Text))
        {
            StatusTextBlock.Text = "⚠️ Rien à sauvegarder";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
            return;
        }
        
        try
        {
            if (_currentEditingFilePath != null)
            {
                // Mise à jour fichier existant
                var content = File.ReadAllText(_currentEditingFilePath);
                content = content.Replace("status: \"brouillon\"", "status: \"brouillon\""); // Garder brouillon
                File.WriteAllText(_currentEditingFilePath, LetterEditText.Text);
                
                // Finaliser
                var (success, message) = _letterService.ValidateLetter(_currentEditingFilePath);
                
                StatusTextBlock.Text = success ? "✅ Courrier sauvegardé et finalisé" : $"⚠️ {message}";
                StatusTextBlock.Foreground = new SolidColorBrush(success ? Colors.Green : Colors.Orange);
            }
            
            // Retour mode lecture
            LetterEditText.IsReadOnly = true;
            LetterEditText.Background = new SolidColorBrush(Color.FromRgb(250, 250, 250));
            
            ModifierLetterButton.Visibility = Visibility.Visible;
            SupprimerLetterButton.Visibility = Visibility.Visible;
            SauvegarderLetterButton.IsEnabled = false;
            
            RefreshLettersList();
        }
        catch (Exception ex)
        {
            StatusTextBlock.Text = $"❌ {ex.Message}";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
        }
    }

    private void AddChatMessage(string author, string message, Color color)
    {
        var messageBlock = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Padding = new Thickness(8)
        };

        var headerRun = new Run($"{author}\n")
        {
            FontWeight = FontWeights.Bold,
            Foreground = new SolidColorBrush(color),
            FontSize = 11
        };

        var messageRun = new Run(message)
        {
            FontSize = 12,
            Foreground = new SolidColorBrush(Colors.Black)
        };

        messageBlock.Inlines.Add(headerRun);
        messageBlock.Inlines.Add(messageRun);

        var border = new Border
        {
            Child = messageBlock,
            Margin = new Thickness(0, 0, 0, 10),
            Background = new SolidColorBrush(Color.FromRgb(245, 245, 245)),
            BorderBrush = new SolidColorBrush(color),
            BorderThickness = new Thickness(2, 0, 0, 0)
        };

        ChatList.Children.Add(border);
        ChatScrollViewer.ScrollToEnd();
    }
}
