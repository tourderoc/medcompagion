using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using MedCompanion.Commands;
using MedCompanion.Models;
using MedCompanion.Services;
using MedCompanion.Services.LLM;
using MedCompanion.Dialogs;

namespace MedCompanion;

public partial class MainWindow : Window
{
    private readonly PathService _pathService;
    private readonly OpenAIService _openAIService;
    private readonly StorageService _storageService;
    private readonly ContextLoader _contextLoader;
    private readonly ParsingService _parsingService;
    private readonly PatientIndexService _patientIndex;
    private readonly LetterService _letterService;
    private readonly TemplateExtractorService _templateExtractor;
    private readonly TemplateManagerService _templateManager;
    private readonly AttestationService _attestationService;
    private readonly FormulaireAssistantService _formulaireService;
    private readonly OrdonnanceService _ordonnanceService;
    private readonly SynthesisService _synthesisService;
    private readonly AppSettings _settings;
    
    // Services LLM
    private LLMServiceFactory _llmFactory;
    private LLMWarmupService _warmupService;
    private ILLMService? _currentLLMService;
    
    // ViewModels MVVM (propriété publique pour binding XAML)
    public ViewModels.PatientSearchViewModel PatientSearchViewModel { get; }
    public ViewModels.OrdonnanceViewModel OrdonnanceViewModel { get; }
    public ViewModels.NoteViewModel NoteViewModel { get; }
    public ViewModels.AttestationViewModel AttestationViewModel { get; }

    
    private PatientIndexEntry? _selectedPatient;
    
    private string? _currentEditingFilePath;
    
    // Instance unique du dialogue Prompts
    private PromptsAnalysisDialog? _promptsDialog;
    
    // Toggle liste patients
    private bool _isPatientsListVisible = false;
    
    // Référence au Grid parent pour gérer les RowDefinitions dynamiquement
    private Grid? _notesGrid;
    
    // Historique de chat temporaire (mémoire RAM - 3 derniers échanges max)
    private List<ChatExchange> _chatHistory = new();
    private List<ChatExchange> _savedChatExchanges = new();
    
    // Templates personnalisés - données temporaires pour l'extraction
    private string? _currentExtractedTemplate;
    private List<string> _currentExtractedVariables = new();
    
    // Modèles de courriers types
    private readonly Dictionary<string, string> _letterTemplates = new()
    {
        ["Demande de PAP à l'établissement scolaire"] = @"# Objet : Demande de Plan d'Accompagnement Personnalisé (PAP) pour {{Nom_Prenom}}

À l'attention de : {{Destinataire}}  
École : {{Ecole}}  
Classe : {{Classe}}

Madame, Monsieur,

**Contexte clinique :**

{{Nom_Prenom}}, âgé(e) de {{Age}} ans, est actuellement suivi(e) en pédopsychiatrie pour {{Trouble_Principal}}.  
Ces difficultés se traduisent par {{Description_Symptomes}} et ont un impact sur ses apprentissages scolaires, sa concentration et/ou son comportement en classe.  
La mise en place d'un Plan d'Accompagnement Personnalisé (PAP) permettrait d'adapter l'environnement scolaire afin de soutenir ses capacités et de prévenir la fatigabilité.

**Objectif de la demande :**

Faciliter la réussite scolaire et le bien-être de {{Prenom}} à travers des ajustements pédagogiques cohérents avec ses besoins spécifiques, tout en favorisant son autonomie et sa confiance.

**Aménagements pédagogiques recommandés :**

1. {{Aménagement_1}}  
2. {{Aménagement_2}}  
3. {{Aménagement_3}}  
4. {{Aménagement_4}}  
5. {{Aménagement_5}}

Ces aménagements visent à compenser les difficultés identifiées, à réduire les sources de surcharge cognitive et émotionnelle, et à renforcer la stabilité du cadre scolaire.  
Ils peuvent être ajustés par l'équipe éducative en concertation avec la famille et les professionnels de santé, selon l'évolution de la situation de {{Prenom}}.

**Durée et suivi :**

Une réévaluation pourra être envisagée dans {{Delai_Reevaluation}} ou à la demande de l'équipe pédagogique en cas d'évolution significative.

Je reste à votre disposition pour tout échange complémentaire ou pour participer à une réunion d'équipe éducative si nécessaire.

Veuillez agréer, Madame, Monsieur, l'expression de ma considération distinguée.",

        ["Feuille de route pour les parents"] = @"# Feuille de route pour les parents de {{Prenom}}

**Motif principal :**

Vous consultez aujourd'hui car {{Prenom}} présente {{Motif_Principal}}.  
L'objectif de cette feuille est de vous donner quelques repères simples pour l'aider au quotidien.

**Axes de travail :**

*L'IA analysera le contexte et proposera 2-3 axes pertinents (Sommeil, Écrans, Émotions, Concentration, Opposition, Autonomie, etc.) avec des conseils concrets et cases à cocher.*

**Message du pédopsy :**

L'important n'est pas de tout faire parfaitement, mais d'observer ce qui aide {{Prenom}} à se sentir mieux.  
Ces conseils sont une première base que nous ajusterons ensemble selon votre vécu.

**Suivi :**

Nous referons le point lors de notre prochain rendez-vous le {{Date_Prochain_RDV}}.",

        ["Demande d'évaluation cardio + ECG"] = @"# Objet : Demande d'évaluation cardiovasculaire pré-thérapeutique

Cher confrère,

Je sollicite votre expertise pour {{Nom_Prenom}}, né(e) le {{Date_Naissance}}, suivi en pédopsychiatrie.

**Contexte clinique :**

L'enfant présente {{Diagnostic}} nécessitant une prise en charge médicamenteuse par {{Medicament}}.

**Demande :**

Avant l'instauration de ce traitement, je sollicite :
- Un **examen cardiovasculaire complet**
- Un **électrocardiogramme (ECG)**
- Votre **avis** sur la compatibilité cardiologique du traitement envisagé

**Antécédents :**

{{Antecedents_Cardio}}

Je vous remercie par avance pour votre collaboration et reste à votre disposition pour tout renseignement complémentaire."
    };

    public MainWindow()
    {
        InitializeComponent();
        
        _settings = new AppSettings();
        _pathService = new PathService();
        
        // IMPORTANT: Initialiser le système LLM de manière synchrone d'abord
        _llmFactory = new LLMServiceFactory(_settings);
        _warmupService = new LLMWarmupService(_llmFactory, _settings);
        
        // Initialisation synchrone minimale pour éviter le null
        _llmFactory.InitializeAsync().Wait();
        _currentLLMService = _llmFactory.GetCurrentProvider();
        _openAIService = new OpenAIService(_llmFactory); // Passer la factory pour changement dynamique
        
        // Maintenant on peut initialiser les services qui dépendent de _openAIService
        _storageService = new StorageService(_pathService);
        _contextLoader = new ContextLoader(_storageService);
        _parsingService = new ParsingService();
        _patientIndex = new PatientIndexService(_pathService);
        _letterService = new LetterService(_openAIService, _contextLoader, _storageService);
        _templateExtractor = new TemplateExtractorService(_openAIService);
        _templateManager = new TemplateManagerService();
        _attestationService = new AttestationService(_storageService, _pathService, _letterService, _openAIService);
        _formulaireService = new FormulaireAssistantService(_openAIService);
        _ordonnanceService = new OrdonnanceService(_letterService, _storageService);
        _synthesisService = new SynthesisService(_openAIService, _storageService, _contextLoader, _pathService);
        // Initialiser OrdonnanceViewModel
OrdonnanceViewModel = new ViewModels.OrdonnanceViewModel(_ordonnanceService);
OrdonnanceViewModel.GenerateIDERequested += (s, e) => {
    IDEOrdonnanceButton_Click(null, new RoutedEventArgs());
};
OrdonnanceViewModel.ActionCompleted += (s, message) => {
    StatusTextBlock.Text = message;
    if (message.StartsWith("✅"))
        StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
    else
        StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
};

        // Initialiser NoteViewModel
        NoteViewModel = new ViewModels.NoteViewModel(_storageService, _openAIService);
        // Initialiser AttestationViewModel
AttestationViewModel = new ViewModels.AttestationViewModel(_attestationService, _pathService);

// Connecter les événements
AttestationViewModel.StatusMessageChanged += (s, msg) => {
    StatusTextBlock.Text = msg;
    StatusTextBlock.Foreground = new SolidColorBrush(
        msg.StartsWith("✅") ? Colors.Green :
        msg.StartsWith("❌") ? Colors.Red :
        msg.StartsWith("⏳") ? Colors.Blue : Colors.Gray);
};

AttestationViewModel.AttestationContentLoaded += (s, content) => {
    AttestationPreviewText.Document = MarkdownFlowDocumentConverter.MarkdownToFlowDocument(content);
};

AttestationViewModel.ErrorOccurred += (s, e) => {
    MessageBox.Show(e.message, e.title, MessageBoxButton.OK, MessageBoxImage.Error);
};

AttestationViewModel.InfoMessageRequested += (s, e) => {
    MessageBox.Show(e.message, e.title, MessageBoxButton.OK, MessageBoxImage.Information);
};

AttestationViewModel.FileOpenRequested += (s, path) => {
    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { 
        FileName = path, UseShellExecute = true 
    });
};

AttestationViewModel.AttestationInfoDialogRequested += (s, dialog) => {
    dialog.Owner = this;
    dialog.ShowDialog();
};

AttestationViewModel.CustomAttestationDialogRequested += (s, dialog) => {
    dialog.Owner = this;
    dialog.ShowDialog();
};

        
        // Connecter les événements NoteViewModel
        NoteViewModel.StatusMessageChanged += OnNoteStatusChanged;
        NoteViewModel.NoteContentLoaded += OnNoteContentLoaded;
        NoteViewModel.NoteStructured += OnNoteStructured;
        NoteViewModel.NoteSaveRequested += OnNoteSaveRequested;
        NoteViewModel.NoteDeleteRequested += OnNoteDeleteRequested;
        NoteViewModel.NotesListRefreshRequested += OnNotesListRefreshRequested;
        NoteViewModel.NoteClearedAfterSave += OnNoteClearedAfterSave;
        NoteViewModel.PatientListRefreshRequested += OnPatientListRefreshRequested;
        NoteViewModel.NoteSaved += OnNoteSaved;
        
        // IMPORTANT: Abonnement PropertyChanged pour forcer la mise à jour du RichTextBox
        // (le binding WPF standard ne fonctionne pas bien avec RichTextBox.IsReadOnly)
        NoteViewModel.PropertyChanged += NoteViewModel_PropertyChanged;
        
        // IMPORTANT: Handler TextChanged pour activer le bouton Sauvegarder lors des modifications
        StructuredNoteText.TextChanged += StructuredNoteText_TextChanged;
        
        // Initialiser le ViewModel de recherche patient
        PatientSearchViewModel = new ViewModels.PatientSearchViewModel(_patientIndex);
        
        // IMPORTANT : Définir le DataContext APRÈS avoir créé tous les ViewModels
        this.DataContext = this;
        PatientSearchViewModel.PatientSelected += (s, patient) => {
            if (patient != null) LoadPatientAsync(patient);
        };
        PatientSearchViewModel.CreatePatientRequested += (s, query) => {
            // Parser le texte avec Doctolib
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
                    // Créer PatientIndexEntry et charger immédiatement
                    var newPatient = new PatientIndexEntry
                    {
                        Id = id,
                        Prenom = dialog.Result.Prenom,
                        Nom = dialog.Result.Nom,
                        Dob = dialog.Result.Dob,
                        Sexe = dialog.Result.Sexe,
                        DirectoryPath = path
                    };
                    
                    LoadPatientAsync(newPatient);
                    
                    // Rafraîchir la liste des patients pour afficher le nouveau patient
                    LoadPatientsInPanel();
                }
                else
                {
                    StatusTextBlock.Text = $"❌ {message}";
                    StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
                }
            }
        };
        
        // Vérifier la clé API
        if (!_openAIService.IsApiKeyConfigured())
        {
            StatusTextBlock.Text = "⚠️ Clé API OpenAI non configurée. Définissez OPENAI_API_KEY.";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
        }
        
        // Initialiser l'index patient
        InitializePatientIndex();
        
        // Charger templates personnalisés et intégrer dans le ComboBox
        LoadCustomTemplates();
        
        // Wire events
        WireSearchEvents();
        
        // Lancer le warm-up automatique
        InitializeLLMSystem();
    }
    
    // ===== SYSTÈME LLM =====
    
    private async void InitializeLLMSystem()
    {
        try
        {
            // La factory est déjà initialisée de manière synchrone dans le constructeur
            // On lance juste le warm-up en arrière-plan
            
            // S'abonner aux événements de warm-up
            _warmupService.StatusChanged += OnLLMWarmupStatusChanged;
            
            // Charger les modèles Ollama disponibles et peupler le ComboBox
            await PopulateLLMComboBoxAsync();
            
            // Lancer le warm-up automatique en arrière-plan
            _ = Task.Run(async () =>
            {
                await _warmupService.WarmupAsync();
            });
        }
        catch (Exception ex)
        {
            Dispatcher.Invoke(() =>
            {
                StatusTextBlock.Text = $"❌ Erreur initialisation LLM: {ex.Message}";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
            });
        }
    }
    
    private void OnLLMWarmupStatusChanged(object? sender, WarmupStatusEventArgs e)
    {
        Dispatcher.Invoke(() =>
        {
            // Mettre à jour l'indicateur selon le statut
            switch (e.Status)
            {
                case "initializing":
                case "checking":
                case "warming":
                    LLMStatusIndicator.Background = new SolidColorBrush(Color.FromRgb(255, 193, 7)); // Orange
                    LLMStatusIndicator.ToolTip = e.Message;
                    break;
                
                case "ready":
                    LLMStatusIndicator.Background = new SolidColorBrush(Color.FromRgb(76, 175, 80)); // Vert
                    LLMStatusIndicator.ToolTip = e.Message;
                    _currentLLMService = _llmFactory.GetCurrentProvider();
                    break;
                
                case "error":
                    LLMStatusIndicator.Background = new SolidColorBrush(Color.FromRgb(244, 67, 54)); // Rouge
                    LLMStatusIndicator.ToolTip = e.Message;
                    break;
                
                case "fallback":
                case "warning":
                    LLMStatusIndicator.Background = new SolidColorBrush(Color.FromRgb(255, 152, 0)); // Orange foncé
                    LLMStatusIndicator.ToolTip = e.Message;
                    break;
            }
            
            // Mettre à jour le texte de statut
            StatusTextBlock.Text = e.Message;
            StatusTextBlock.Foreground = new SolidColorBrush(
                e.Status == "ready" ? Colors.Green :
                e.Status == "error" ? Colors.Red :
                Colors.Blue
            );
        });
    }
    
    private async Task PopulateLLMComboBoxAsync()
    {
        try
        {
            LLMModelCombo.Items.Clear();
            
            // Vérifier si Ollama est disponible
            var ollamaAvailable = await _llmFactory.IsOllamaAvailableAsync();
            
            if (ollamaAvailable)
            {
                // Récupérer les modèles Ollama
                var ollamaModels = await _llmFactory.GetAvailableOllamaModelsAsync();
                
                if (ollamaModels.Any())
                {
                    // Ajouter header LOCAL
                    var localHeader = new ComboBoxItem
                    {
                        Content = "🖥️ LOCAL (Ollama)",
                        IsEnabled = false,
                        FontWeight = FontWeights.Bold,
                        Foreground = new SolidColorBrush(Color.FromRgb(76, 175, 80))
                    };
                    LLMModelCombo.Items.Add(localHeader);
                    
                    // Ajouter chaque modèle Ollama
                    foreach (var model in ollamaModels)
                    {
                        var item = new ComboBoxItem
                        {
                            Content = $"  {model}",
                            Tag = new { Provider = "Ollama", Model = model }
                        };
                        LLMModelCombo.Items.Add(item);
                    }
                    
                    // Séparateur
                    var separator = new ComboBoxItem
                    {
                        Content = "─────────────",
                        IsEnabled = false
                    };
                    LLMModelCombo.Items.Add(separator);
                }
            }
            
            // Ajouter header CLOUD
            var cloudHeader = new ComboBoxItem
            {
                Content = "☁️ CLOUD (OpenAI)",
                IsEnabled = false,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(52, 152, 219))
            };
            LLMModelCombo.Items.Add(cloudHeader);
            
            // Ajouter OpenAI
            var openAIItem = new ComboBoxItem
            {
                Content = $"  {_settings.OpenAIModel}",
                Tag = new { Provider = "OpenAI", Model = _settings.OpenAIModel }
            };
            LLMModelCombo.Items.Add(openAIItem);
            
            // Sélectionner le modèle actuel selon la config
            SelectCurrentModel();
        }
        catch (Exception ex)
        {
            StatusTextBlock.Text = $"⚠️ Erreur chargement modèles: {ex.Message}";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
        }
    }
    
    private void SelectCurrentModel()
    {
        foreach (var item in LLMModelCombo.Items)
        {
            if (item is ComboBoxItem comboItem && comboItem.Tag != null)
            {
                var tag = comboItem.Tag as dynamic;
                if (tag.Provider == _settings.LLMProvider && 
                    (_settings.LLMProvider == "OpenAI" || tag.Model == _settings.OllamaModel))
                {
                    LLMModelCombo.SelectedItem = comboItem;
                    return;
                }
            }
        }
    }
    
    private async void LLMModelCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LLMModelCombo.SelectedItem is not ComboBoxItem selectedItem || selectedItem.Tag == null)
            return;
        
        try
        {
            var tag = selectedItem.Tag as dynamic;
            var provider = tag.Provider as string;
            var model = tag.Model as string;
            
            // Indicateur en orange pendant le changement
            LLMStatusIndicator.Background = new SolidColorBrush(Color.FromRgb(255, 193, 7));
            LLMStatusIndicator.ToolTip = $"Changement vers {provider} ({model})...";
            
            StatusTextBlock.Text = $"⏳ Changement vers {provider} ({model})...";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Blue);
            
            // Effectuer le changement avec warm-up
            var (success, message) = await _llmFactory.SwitchProviderAsync(provider, model);
            
            if (success)
            {
                _currentLLMService = _llmFactory.GetCurrentProvider();
                
                LLMStatusIndicator.Background = new SolidColorBrush(Color.FromRgb(76, 175, 80)); // Vert
                LLMStatusIndicator.ToolTip = message;
                
                StatusTextBlock.Text = message;
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
            }
            else
            {
                LLMStatusIndicator.Background = new SolidColorBrush(Color.FromRgb(244, 67, 54)); // Rouge
                LLMStatusIndicator.ToolTip = message;
                
                StatusTextBlock.Text = $"❌ {message}";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
                
                // Revenir à la sélection précédente
                SelectCurrentModel();
            }
        }
        catch (Exception ex)
        {
            StatusTextBlock.Text = $"❌ Erreur: {ex.Message}";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
            
            LLMStatusIndicator.Background = new SolidColorBrush(Color.FromRgb(244, 67, 54));
            LLMStatusIndicator.ToolTip = $"Erreur: {ex.Message}";
        }
    }

    // ===== INITIALISATION =====
    
    private async void InitializePatientIndex()
    {
        StatusTextBlock.Text = "⏳ Chargement de l'index patients...";
        StatusTextBlock.Foreground = new SolidColorBrush(Colors.Blue);
        
        await _patientIndex.ScanAsync();
        _patientIndex.StartWatching();
        
        // Charger automatiquement tous les patients dans le panneau fixe
        LoadPatientsInPanel();
        
        StatusTextBlock.Text = "✓ Prêt";
        StatusTextBlock.Foreground = new SolidColorBrush(Colors.Gray);
    }

    private void WireSearchEvents()
    {
        // OBSOLETE: SearchBox.TextChanged - Remplacé par binding MVVM sur SearchText
        // OBSOLETE: SearchBox.KeyDown - Remplacé par InputBindings XAML (↑↓ Entrée Escape)
        SearchBox.GotFocus += SearchBox_GotFocus;
        SearchBox.LostFocus += SearchBox_LostFocus;
        
        // Intercepter le collage pour forcer le texte brut uniquement
        DataObject.AddPastingHandler(SearchBox, OnSearchBoxPaste);
        
        // OBSOLETE: SuggestList event handlers - Remplacés par InputBindings XAML
        // OBSOLETE: ValidateBtn.Click - Remplacé par Command binding XAML
        
        AnalysePromptsBtn.Click += AnalysePromptsBtn_Click;
        OpenPatientFolderBtn.Click += OpenPatientFolderBtn_Click;
        
        // OBSOLETE: NotesList.SelectionChanged - Géré par binding SelectedItem sur NoteViewModel.SelectedNote
        // RichTextBox n'a pas besoin de TextChanged pour activer le bouton
        
        LettersList.SelectionChanged += LettersList_SelectionChanged;
        LettersList.MouseDoubleClick += LettersList_MouseDoubleClick;
        
        ChatInput.KeyDown += ChatInput_KeyDown;
        ChatInput.TextChanged += ChatInput_TextChanged;
        ChatSendBtn.Click += ChatSendBtn_Click;
        
        // Échanges sauvegardés
        SavedExchangesList.SelectionChanged += SavedExchangesList_SelectionChanged;
        ViewSavedExchangeBtn.Click += ViewSavedExchangeBtn_Click;
        DeleteSavedExchangeBtn.Click += DeleteSavedExchangeBtn_Click;
        
        LetterEditText.TextChanged += LetterEditText_TextChanged;
        ModifierLetterButton.Click += ModifierLetterButton_Click;
        SupprimerLetterButton.Click += SupprimerLetterButton_Click;
        SauvegarderLetterButton.Click += SauvegarderLetterButton_Click;
        ImprimerLetterButton.Click += ImprimerLetterButton_Click;
        
        TemplateLetterCombo.SelectionChanged += TemplateLetterCombo_SelectionChanged;
        
        // Templates personnalisés
        AnalyzeLetterBtn.Click += AnalyzeLetterBtn_Click;
        SaveTemplateBtn.Click += SaveTemplateBtn_Click;
        PreviewTemplateBtn.Click += PreviewTemplateBtn_Click;
        EditTemplateBtn.Click += EditTemplateBtn_Click;
        DeleteTemplateBtn.Click += DeleteTemplateBtn_Click;
        
        // Attestations
        AttestationTypeCombo.SelectionChanged += AttestationTypeCombo_SelectionChanged;
        GenererAttestationButton.Click += GenererAttestationButton_Click;
        
        AttestationsList.SelectionChanged += AttestationsList_SelectionChanged;
        AttestationsList.MouseDoubleClick += AttestationsList_MouseDoubleClick;
        ModifierAttestationButton.Click += ModifierAttestationButton_Click;
        SupprimerAttestationButton.Click += SupprimerAttestationButton_Click;
        ImprimerAttestationButton.Click += ImprimerAttestationButton_Click;
        
        // Formulaires
        FormulaireTypeCombo.SelectionChanged += FormulaireTypeCombo_SelectionChanged;
        PreremplirFormulaireButton.Click += PreremplirFormulaireButton_Click;
        
        // Synthèse
        GenerateSynthesisButton.Click += GenerateSynthesisButton_Click;
    }
    

    
    private void ResetPatientUI()
    {
        // Réinitialiser le fichier en cours d'édition
        _currentEditingFilePath = null;
        
        // RESET MÉMOIRE CHAT
        _chatHistory.Clear();
        _savedChatExchanges.Clear();
        
        // Reset le ViewModel de Note
        NoteViewModel.Reset();
        
        // Vider les champs de texte
        RawNoteText.Text = string.Empty;
        StructuredNoteText.Document = new FlowDocument();
        ChatInput.Text = string.Empty;
        
        // Vider le chat
        ChatList.Children.Clear();
        
        // Note: NotesList.ItemsSource sera géré automatiquement par le binding sur NoteViewModel.Notes
        
        // NE PAS contrôler manuellement la visibilité - le binding MVVM s'en charge via NoteViewModel.Reset() !
        
        // Remettre zone structurée en readonly
        StructuredNoteText.IsReadOnly = true;
        StructuredNoteText.Background = new SolidColorBrush(Color.FromRgb(250, 250, 250));
        
        // Désélectionner tout élément dans la liste des courriers (IMPORTANT: avant de vider)
        LettersList.SelectedItem = null;
        LettersList.SelectedIndex = -1;
        
        // Vider la liste des courriers
        LettersList.ItemsSource = null;
        
        // IMPORTANT: Réinitialiser complètement la zone courrier ET le ComboBox
        try
        {
            // Créer un tout nouveau FlowDocument vide
            var emptyDoc = new FlowDocument();
            LetterEditText.Document = emptyDoc;
            LetterEditText.IsReadOnly = true;
            LetterEditText.Background = new SolidColorBrush(Color.FromRgb(250, 250, 250));
        }
        catch
        {
            // En cas d'erreur, forcer la réinitialisation
            LetterEditText.Document = null;
            LetterEditText.Document = new FlowDocument();
        }
        
        // Réinitialiser les boutons courrier
        ModifierLetterButton.Visibility = Visibility.Collapsed;
        SupprimerLetterButton.Visibility = Visibility.Collapsed;
        SauvegarderLetterButton.IsEnabled = false;
        ImprimerLetterButton.Visibility = Visibility.Collapsed;
        
        // Réinitialiser le sélecteur de modèles de courrier
        TemplateLetterCombo.SelectedIndex = 0;
        
        // ===== RÉINITIALISER LA SECTION ATTESTATIONS =====
        
        // Désélectionner tout élément dans la liste des attestations
        AttestationsList.SelectedItem = null;
        AttestationsList.SelectedIndex = -1;
        
        // Vider la liste des attestations
        AttestationsList.ItemsSource = null;
        
        // Reset le ComboBox de type d'attestation
        AttestationTypeCombo.SelectedIndex = 0;
        
        // Vider et réinitialiser la zone de prévisualisation
        AttestationPreviewText.Document = new FlowDocument();
        AttestationPreviewText.IsReadOnly = true;
        AttestationPreviewText.Background = new SolidColorBrush(Color.FromRgb(250, 250, 250));
        
        // Réinitialiser le bouton Générer
        GenererAttestationButton.Content = "✨ Générer attestation";
        GenererAttestationButton.IsEnabled = false;
        GenererAttestationButton.Background = new SolidColorBrush(Color.FromRgb(155, 89, 182)); // Violet
        
        // Masquer les boutons d'action
        ModifierAttestationButton.Visibility = Visibility.Collapsed;
        SupprimerAttestationButton.Visibility = Visibility.Collapsed;
        ImprimerAttestationButton.Visibility = Visibility.Collapsed;
        
        // Masquer les boutons des échanges sauvegardés
        ViewSavedExchangeBtn.Visibility = Visibility.Collapsed;
        LetterFromChatBtn.Visibility = Visibility.Collapsed;
        DeleteSavedExchangeBtn.Visibility = Visibility.Collapsed;
        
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

    // OBSOLETE: RefreshNotesList - Le binding sur NoteViewModel.Notes se met à jour automatiquement
    // Cette méthode n'est plus nécessaire avec MVVM
    
    // OBSOLETE: NotesList_SelectionChanged - Géré par binding SelectedItem sur NoteViewModel.SelectedNote
    // Les events OnNoteContentLoaded, OnNoteStatusChanged, etc. gèrent l'affichage
    
    /// <summary>
    /// Nettoie le YAML d'un contenu Markdown (retire le bloc --- ... ---)
    /// </summary>
    private string CleanYamlFromMarkdown(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
            return content;
        
        // Vérifier si le contenu commence par ---
        if (!content.TrimStart().StartsWith("---"))
            return content;
        
        var lines = content.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
        bool inYaml = false;
        int yamlEndIndex = 0;
        
        for (int i = 0; i < lines.Length; i++)
        {
            if (i == 0 && lines[i].Trim() == "---")
            {
                inYaml = true;
                continue;
            }
            if (inYaml && lines[i].Trim() == "---")
            {
                yamlEndIndex = i + 1;
                break;
            }
        }
        
        if (yamlEndIndex > 0 && yamlEndIndex < lines.Length)
        {
            // Retourner tout après le second ---
            return string.Join("\n", lines.Skip(yamlEndIndex)).TrimStart();
        }
        
        return content;
    }
    
   
    
    // ===== COURRIERS =====
    
   
    
   
    
    
    // ===== HANDLERS COURRIERS DÉDIÉS =====
    
   
    
   
    
   
    

    private void AddChatMessage(string author, string message, Color color, string? exchangeId = null)
    {
        // Vérification de sécurité
        if (ChatList == null || ChatScrollViewer == null)
        {
            System.Diagnostics.Debug.WriteLine($"[WARNING] ChatList or ChatScrollViewer is null. Message: {author}: {message}");
            return;
        }
        
        // Créer un Grid pour contenir le message + bouton sauvegarder
        var messageGrid = new Grid();
        messageGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        messageGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        
        // DIFFÉRENCIER messages IA (formatage riche) vs messages utilisateur (texte simple)
        if (author == "IA" || author == "📖 IA (archivé)")
        {
            // Messages IA → RichTextBox avec formatage Markdown
            var richTextBox = new RichTextBox
            {
                IsReadOnly = false,
                BorderThickness = new Thickness(0),
                Background = new SolidColorBrush(Colors.Transparent),
                Padding = new Thickness(8),
                FontFamily = new FontFamily("Segoe UI, Arial"),
                FontSize = 12,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            
            try
            {
                // Convertir Markdown en FlowDocument formaté
                richTextBox.Document = MarkdownFlowDocumentConverter.MarkdownToFlowDocument(message);
            }
            catch
            {
                // En cas d'erreur, afficher en texte brut
                var doc = new FlowDocument();
                doc.Blocks.Add(new Paragraph(new Run(message)));
                richTextBox.Document = doc;
            }
            
            Grid.SetColumn(richTextBox, 0);
            messageGrid.Children.Add(richTextBox);
        }
        else
        {
            // Messages utilisateur/système → TextBox éditable (comportement actuel)
            var messageBox = new TextBox
            {
                TextWrapping = TextWrapping.Wrap,
                Padding = new Thickness(8),
                FontFamily = new FontFamily("Segoe UI Emoji, Segoe UI, Arial"),
                IsReadOnly = false, // ÉDITABLE
                AcceptsReturn = true, // Permet les retours à la ligne
                BorderThickness = new Thickness(0),
                Background = new SolidColorBrush(Colors.Transparent),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                FontSize = 12
            };

            // Construire le texte complet avec en-tête et message
            var fullText = $"{author}\n{message}";
            messageBox.Text = fullText;
            
            // Stocker l'auteur et la couleur dans le Tag pour formatage ultérieur si nécessaire
            messageBox.Tag = new { Author = author, Color = color };
            
            Grid.SetColumn(messageBox, 0);
            messageGrid.Children.Add(messageBox);
        }
        
        // Ajouter bouton "💾" seulement pour les messages IA
        if (author == "IA" && _chatHistory.Count > 0)
        {
            var saveButton = new Button
            {
                Content = "💾",
                Width = 30,
                Height = 30,
                Margin = new Thickness(5, 5, 5, 0),
                VerticalAlignment = VerticalAlignment.Top,
                Background = new SolidColorBrush(Color.FromRgb(52, 152, 219)),
                Foreground = new SolidColorBrush(Colors.White),
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                ToolTip = "Sauvegarder cet échange"
            };
            
            // Stocker l'index de l'échange dans le Tag
            var exchangeIndex = _chatHistory.Count - 1;
            saveButton.Tag = exchangeIndex;
            saveButton.Click += SaveExchangeButton_Click;
            
            Grid.SetColumn(saveButton, 1);
            messageGrid.Children.Add(saveButton);
        }

        var border = new Border
        {
            Child = messageGrid,
            Margin = new Thickness(0, 0, 0, 10),
            Background = new SolidColorBrush(Color.FromRgb(245, 245, 245)),
            BorderBrush = new SolidColorBrush(color),
            BorderThickness = new Thickness(2, 0, 0, 0)
        };
        
        // IMPORTANT: Stocker l'ID de l'échange dans le Tag du Border pour le retrouver plus tard
        if (!string.IsNullOrEmpty(exchangeId))
        {
            border.Tag = exchangeId;
        }

        ChatList.Children.Add(border);
        ChatScrollViewer.ScrollToEnd();
    }

    /// <summary>
    /// Parse le Markdown et ajoute les Inlines formatés au TextBlock
    /// </summary>
    private void ParseMarkdownToInlines(string text, TextBlock textBlock, Color defaultColor)
    {
        if (string.IsNullOrWhiteSpace(text))
            return;

        var lines = text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);

        for (int i = 0; i < lines.Length; i++)
        {
            var line = lines[i];

            // Ligne vide → Saut de ligne
            if (string.IsNullOrWhiteSpace(line))
            {
                textBlock.Inlines.Add(new LineBreak());
                continue;
            }

            // Titre H1 (# Titre)
            if (line.StartsWith("# "))
            {
                var titleText = line.Substring(2).Trim();
                textBlock.Inlines.Add(new Run(titleText)
                {
                    FontSize = 16,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(44, 62, 80))
                });
                textBlock.Inlines.Add(new LineBreak());
                continue;
            }

            // Titre H2 (## Sous-titre)
            if (line.StartsWith("## "))
            {
                var subtitleText = line.Substring(3).Trim();
                textBlock.Inlines.Add(new Run(subtitleText)
                {
                    FontSize = 14,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(52, 73, 94))
                });
                textBlock.Inlines.Add(new LineBreak());
                continue;
            }

            // Titre H3 (### Sous-sous-titre)
            if (line.StartsWith("### ") && !line.StartsWith("#### "))
            {
                var h3Text = line.Substring(4).Trim();
                textBlock.Inlines.Add(new Run(h3Text)
                {
                    FontSize = 13,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(Color.FromRgb(52, 73, 94))
                });
                textBlock.Inlines.Add(new LineBreak());
                continue;
            }

            // Titre H4 (#### Sous-sous-sous-titre)
            if (line.StartsWith("#### "))
            {
                var h4Text = line.Substring(5).Trim();
                textBlock.Inlines.Add(new Run(h4Text)
                {
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(Color.FromRgb(52, 73, 94))
                });
                textBlock.Inlines.Add(new LineBreak());
                continue;
            }

            // Liste à puces (- Item ou * Item)
            if (line.TrimStart().StartsWith("- ") || line.TrimStart().StartsWith("* "))
            {
                var indent = line.Length - line.TrimStart().Length;
                var bulletText = line.TrimStart().Substring(2);

                // Indentation
                if (indent > 0)
                {
                    textBlock.Inlines.Add(new Run(new string(' ', indent)));
                }

                // Puce
                textBlock.Inlines.Add(new Run("• ")
                {
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(52, 152, 219))
                });

                // Texte de la puce avec styles inline
                ParseInlineStyles(bulletText, textBlock, defaultColor);
                textBlock.Inlines.Add(new LineBreak());
                continue;
            }

            // Ligne de séparation (---)
            if (line.Trim() == "---" || line.Trim().StartsWith("━━━"))
            {
                textBlock.Inlines.Add(new Run(line)
                {
                    Foreground = new SolidColorBrush(Color.FromRgb(189, 195, 199))
                });
                textBlock.Inlines.Add(new LineBreak());
                continue;
            }

            // Paragraphe normal avec styles inline
            ParseInlineStyles(line, textBlock, defaultColor);
            
            // Ajouter un saut de ligne sauf pour la dernière ligne
            if (i < lines.Length - 1)
            {
                textBlock.Inlines.Add(new LineBreak());
            }
        }
    }

    /// <summary>
    /// Parse les styles inline (**gras**, *italique*, `code`) et ajoute les Runs au TextBlock
    /// </summary>
    private void ParseInlineStyles(string text, TextBlock textBlock, Color defaultColor)
    {
        // Pattern pour capturer: **gras**, *italique*, `code`
        var pattern = @"(\*\*[^*]+\*\*)|(\*[^*]+\*)|(`[^`]+`)";
        var regex = new Regex(pattern);

        int lastIndex = 0;

        foreach (Match match in regex.Matches(text))
        {
            // Texte avant le match (normal)
            if (match.Index > lastIndex)
            {
                var normalText = text.Substring(lastIndex, match.Index - lastIndex);
                textBlock.Inlines.Add(new Run(normalText)
                {
                    FontSize = 12,
                    Foreground = new SolidColorBrush(defaultColor)
                });
            }

            // Texte avec style
            var matchedText = match.Value;

            if (matchedText.StartsWith("**") && matchedText.EndsWith("**"))
            {
                // Gras
                var boldText = matchedText.Substring(2, matchedText.Length - 4);
                textBlock.Inlines.Add(new Run(boldText)
                {
                    FontWeight = FontWeights.Bold,
                    FontSize = 12,
                    Foreground = new SolidColorBrush(defaultColor)
                });
            }
            else if (matchedText.StartsWith("*") && matchedText.EndsWith("*"))
            {
                // Italique
                var italicText = matchedText.Substring(1, matchedText.Length - 2);
                textBlock.Inlines.Add(new Run(italicText)
                {
                    FontStyle = FontStyles.Italic,
                    FontSize = 12,
                    Foreground = new SolidColorBrush(defaultColor)
                });
            }
            else if (matchedText.StartsWith("`") && matchedText.EndsWith("`"))
            {
                // Code inline
                var codeText = matchedText.Substring(1, matchedText.Length - 2);
                textBlock.Inlines.Add(new Run(codeText)
                {
                    FontFamily = new FontFamily("Consolas, Courier New"),
                    FontSize = 11,
                    Background = new SolidColorBrush(Color.FromRgb(240, 240, 240)),
                    Foreground = new SolidColorBrush(Color.FromRgb(199, 37, 78))
                });
            }

            lastIndex = match.Index + match.Length;
        }

        // Texte restant après le dernier match (ou tout le texte s'il n'y a pas de match)
        if (lastIndex < text.Length)
        {
            var remainingText = text.Substring(lastIndex);
            textBlock.Inlines.Add(new Run(remainingText)
            {
                FontSize = 12,
                Foreground = new SolidColorBrush(defaultColor)
            });
        }
    }
    
    // ===== TEMPLATES PERSONNALISÉS =====
    
   
    
    
    // ===== ATTESTATIONS =====
   
    
    // ===== DOCUMENTS =====
    
    private DocumentService _documentService;
    private List<PatientDocument> _allDocuments = new();
    private string _currentDocumentFilter = "all";
    private PatientDocument? _currentSynthesizedDocument;
    private string? _currentSynthesisPath;
    
    /// <summary>
    /// Charge tous les documents du patient dans l'onglet Documents intégré
    /// </summary>
    private async void LoadPatientDocuments()
    {
        if (_selectedPatient == null)
        {
            DocumentsDataGrid.ItemsSource = null;
            DocCountLabel.Text = "Aucun document";
            return;
        }
        
        try
        {
            if (_documentService == null)
            {
                _documentService = new DocumentService(_openAIService, _pathService);
            }
            
            _allDocuments = await _documentService.GetAllDocumentsAsync(_selectedPatient.NomComplet);
            ApplyDocumentFilter(_currentDocumentFilter);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Erreur lors du chargement des documents: {ex.Message}", 
                "Erreur", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
    
    private void ApplyDocumentFilter(string filter)
    {
        _currentDocumentFilter = filter;
        
        var filtered = filter == "all" 
            ? _allDocuments 
            : _allDocuments.Where(d => d.Category == filter).ToList();
        
        if (DocumentsDataGrid != null)
        {
            DocumentsDataGrid.ItemsSource = filtered;
        }
        
        if (DocCountLabel != null)
        {
            var count = filtered.Count;
            DocCountLabel.Text = count == 0 ? "Aucun document" :
                                 count == 1 ? "1 document" :
                                 $"{count} documents";
        }
    }
    
    private void DocCategoriesListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DocCategoriesListBox.SelectedItem is ListBoxItem item && item.Tag is string tag)
        {
            ApplyDocumentFilter(tag);
        }
    }
    
    #region Drag & Drop Documents
    
    private void DocDropZone_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            DocDropZone.Background = new SolidColorBrush(Color.FromRgb(187, 222, 251));
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
        e.Handled = true;
    }
    
    private void DocDropZone_DragLeave(object sender, DragEventArgs e)
    {
        DocDropZone.Background = new SolidColorBrush(Color.FromRgb(227, 242, 253));
    }
    
    private async void DocDropZone_Drop(object sender, DragEventArgs e)
    {
        DocDropZone.Background = new SolidColorBrush(Color.FromRgb(227, 242, 253));
        
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
            await ProcessDocumentFilesAsync(files);
        }
    }
    
    #endregion
    
    #region Browse Files Documents
    
    private async void DocBrowseButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedPatient == null)
        {
            MessageBox.Show("Veuillez d'abord sélectionner un patient.", "Information",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        
        var openFileDialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Sélectionner des documents",
            Filter = "Tous les documents|*.pdf;*.docx;*.doc;*.jpg;*.jpeg;*.png;*.txt|" +
                    "PDF|*.pdf|" +
                    "Word|*.docx;*.doc|" +
                    "Images|*.jpg;*.jpeg;*.png|" +
                    "Texte|*.txt",
            Multiselect = true
        };
        
        if (openFileDialog.ShowDialog() == true)
        {
            await ProcessDocumentFilesAsync(openFileDialog.FileNames);
        }
    }
    
    #endregion
    
    #region Process Files Documents
    
    private async Task ProcessDocumentFilesAsync(string[] filePaths)
    {
        if (filePaths == null || filePaths.Length == 0 || _selectedPatient == null)
            return;
        
        var progressWindow = new Window
        {
            Title = "Import en cours...",
            Width = 400,
            Height = 150,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            ResizeMode = ResizeMode.NoResize,
            WindowStyle = WindowStyle.ToolWindow
        };
        
        var progressPanel = new StackPanel { Margin = new Thickness(20) };
        var progressText = new TextBlock 
        { 
            Text = "Traitement des documents...",
            FontSize = 14,
            Margin = new Thickness(0, 0, 0, 10)
        };
        var progressBar = new ProgressBar 
        { 
            Height = 25,
            IsIndeterminate = true
        };
        var detailText = new TextBlock 
        { 
            Text = "",
            FontSize = 12,
            Foreground = Brushes.Gray,
            Margin = new Thickness(0, 10, 0, 0)
        };
        
        progressPanel.Children.Add(progressText);
        progressPanel.Children.Add(progressBar);
        progressPanel.Children.Add(detailText);
        progressWindow.Content = progressPanel;
        
        progressWindow.Show();
        
        int successCount = 0;
        int errorCount = 0;
        var errors = new List<string>();
        
        for (int i = 0; i < filePaths.Length; i++)
        {
            var filePath = filePaths[i];
            var fileName = Path.GetFileName(filePath);
            
            detailText.Text = $"Traitement: {fileName} ({i + 1}/{filePaths.Length})";
            await Task.Delay(100);
            
            try
            {
                var (success, document, message) = await _documentService.ImportDocumentAsync(
                    filePath, _selectedPatient.DirectoryPath);
                
                if (success)
                {
                    successCount++;
                }
                else
                {
                    errorCount++;
                    errors.Add($"{fileName}: {message}");
                }
            }
            catch (Exception ex)
            {
                errorCount++;
                errors.Add($"{fileName}: {ex.Message}");
            }
        }
        
        progressWindow.Close();
        
        // Recharger la liste
        LoadPatientDocuments();
        
        // Afficher le résumé
        var summary = $"✅ {successCount} document(s) importé(s)";
        if (errorCount > 0)
        {
            summary += $"\n❌ {errorCount} erreur(s)";
            if (errors.Any())
            {
                summary += "\n\nDétails:\n" + string.Join("\n", errors.Take(5));
                if (errors.Count > 5)
                    summary += $"\n... et {errors.Count - 5} autre(s)";
            }
        }
        
        MessageBox.Show(summary, "Import terminé", 
            MessageBoxButton.OK, 
            errorCount > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
    }
    
    #endregion
    
    #region Document Actions
    
    private void DocumentsDataGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DocumentsDataGrid.SelectedItem is PatientDocument document)
        {
            OpenDocument(document);
        }
    }
    
    private async void DocumentsDataGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var isDocumentSelected = DocumentsDataGrid.SelectedItem != null;
        
        if (DeleteDocumentButton != null)
        {
            DeleteDocumentButton.IsEnabled = isDocumentSelected;
        }
        
        // Reset de l'aperçu et des boutons lors du changement de sélection
        if (isDocumentSelected && DocumentsDataGrid.SelectedItem is PatientDocument selectedDocument)
        {
            await UpdateDocumentSynthesisState(selectedDocument);
        }
        else
        {
            // Aucun document sélectionné → Reset complet
            ResetSynthesisPreview();
            if (DocSynthesisButton != null)
            {
                DocSynthesisButton.IsEnabled = false;
            }
        }
    }
    
    /// <summary>
    /// Met à jour l'état de la zone de synthèse en fonction du document sélectionné
    /// </summary>
    private async Task UpdateDocumentSynthesisState(PatientDocument document)
    {
        if (_selectedPatient == null || _documentService == null)
            return;
        
        try
        {
            // Vérifier si une synthèse existe déjà
            var (exists, synthesisPath) = _documentService.GetExistingSynthesis(document, _selectedPatient.NomComplet);
            
            if (exists && !string.IsNullOrEmpty(synthesisPath))
            {
                // SYNTHÈSE EXISTE → Charger automatiquement
                var synthesisContent = await _documentService.LoadSynthesisContentAsync(synthesisPath);
                
                // Convertir Markdown en FlowDocument formaté
                try
                {
                    DocSynthesisPreview.Document = MarkdownFlowDocumentConverter.MarkdownToFlowDocument(synthesisContent);
                }
                catch
                {
                    // En cas d'erreur, afficher texte brut
                    var doc = new FlowDocument();
                    doc.Blocks.Add(new Paragraph(new Run(synthesisContent)));
                    DocSynthesisPreview.Document = doc;
                }
                
                // Stocker le document et le chemin pour suppression
                _currentSynthesizedDocument = document;
                _currentSynthesisPath = synthesisPath;
                
                // Bouton Synthèse INACTIF (gris)
                DocSynthesisButton.IsEnabled = false;
                DocSynthesisButton.Background = new SolidColorBrush(Color.FromRgb(189, 195, 199)); // Gris
                
                // Afficher bouton Supprimer, masquer Enregistrer
                DeleteSynthesisBtn.Visibility = Visibility.Visible;
                SaveSynthesisBtn.Visibility = Visibility.Collapsed;
                CloseSynthesisPreviewBtn.Visibility = Visibility.Visible;
                
                StatusTextBlock.Text = $"✓ Synthèse chargée depuis {Path.GetFileName(synthesisPath)}";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Blue);
            }
            else
            {
                // PAS DE SYNTHÈSE → État par défaut
                ResetSynthesisPreview();
                
                // Bouton Synthèse ACTIF (vert)
                DocSynthesisButton.IsEnabled = true;
                DocSynthesisButton.Background = new SolidColorBrush(Color.FromRgb(76, 175, 80)); // Vert
                
                _currentSynthesizedDocument = null;
                _currentSynthesisPath = null;
            }
        }
        catch (Exception ex)
        {
            StatusTextBlock.Text = $"❌ Erreur vérification synthèse: {ex.Message}";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
        }
    }
    
    /// <summary>
    /// Réinitialise la zone d'aperçu de synthèse
    /// </summary>
    private void ResetSynthesisPreview()
    {
        // Créer un FlowDocument avec un message par défaut
        var doc = new FlowDocument();
        var paragraph = new Paragraph(new Run("Sélectionnez un document et cliquez sur 'Synthèse' pour voir l'aperçu..."))
        {
            Foreground = new SolidColorBrush(Color.FromRgb(127, 140, 141)), // Gris
            FontSize = 13
        };
        doc.Blocks.Add(paragraph);
        DocSynthesisPreview.Document = doc;
        
        DeleteSynthesisBtn.Visibility = Visibility.Collapsed;
        SaveSynthesisBtn.Visibility = Visibility.Collapsed;
        CloseSynthesisPreviewBtn.Visibility = Visibility.Collapsed;
    }
    
    private void OpenDocument(PatientDocument document)
    {
        try
        {
            if (File.Exists(document.FilePath))
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = document.FilePath,
                    UseShellExecute = true
                });
            }
            else
            {
                MessageBox.Show("Le fichier n'existe plus à cet emplacement.", 
                    "Fichier introuvable", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Impossible d'ouvrir le document: {ex.Message}", 
                "Erreur", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
    
    private async void DeleteDocumentButton_Click(object sender, RoutedEventArgs e)
    {
        if (DocumentsDataGrid.SelectedItem is not PatientDocument document)
        {
            MessageBox.Show("Veuillez sélectionner un document à supprimer.", 
                "Information", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        
        if (_selectedPatient == null || _documentService == null)
        {
            MessageBox.Show("Erreur: Patient ou service non initialisé.", 
                "Erreur", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        
        var result = MessageBox.Show(
            $"Êtes-vous sûr de vouloir supprimer ce document ?\n\n" +
            $"Nom: {document.FileName}\n" +
            $"Catégorie: {document.Category}\n" +
            $"Date: {document.DateAddedDisplay}\n\n" +
            $"Cette action est irréversible.",
            "Confirmer la suppression",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning
        );
        
        if (result != MessageBoxResult.Yes)
            return;
        
        try
        {
            StatusTextBlock.Text = "⏳ Suppression en cours...";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
            
            // Utiliser la méthode du service
            var (success, message) = await _documentService.DeleteDocumentAsync(document, _selectedPatient.NomComplet);
            
            if (success)
            {
                // Recharger la liste des documents
                LoadPatientDocuments();
                
                MessageBox.Show("✅ Document supprimé avec succès.", "Succès", 
                    MessageBoxButton.OK, MessageBoxImage.Information);
                
                StatusTextBlock.Text = "✅ Document supprimé";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
            }
            else
            {
                MessageBox.Show($"❌ {message}", "Erreur", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
                
                StatusTextBlock.Text = $"❌ {message}";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Erreur lors de la suppression:\n\n{ex.Message}", 
                "Erreur", MessageBoxButton.OK, MessageBoxImage.Error);
            
            StatusTextBlock.Text = $"❌ Erreur: {ex.Message}";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
        }
    }
    
    private async void DocSynthesisButton_Click(object sender, RoutedEventArgs e)
    {
        if (DocumentsDataGrid.SelectedItem is not PatientDocument selectedDocument)
        {
            MessageBox.Show("Veuillez sélectionner un document pour générer sa synthèse.", 
                "Information", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        
        try
        {
            // Afficher message de chargement dans la zone d'aperçu
            var loadingDoc = new FlowDocument();
            var loadingPara = new Paragraph(new Run($"⏳ Génération de la synthèse en cours...\n\nAnalyse du document: {selectedDocument.FileName}"))
            {
                Foreground = new SolidColorBrush(Color.FromRgb(52, 152, 219)), // Bleu
                FontSize = 13
            };
            loadingDoc.Blocks.Add(loadingPara);
            DocSynthesisPreview.Document = loadingDoc;
            
            // Masquer le bouton Enregistrer pendant la génération
            SaveSynthesisBtn.Visibility = Visibility.Collapsed;
            CloseSynthesisPreviewBtn.Visibility = Visibility.Visible;
            
            StatusTextBlock.Text = "⏳ Génération de la synthèse en cours...";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Blue);
            
            // Générer la synthèse
            var synthesis = await _documentService.GenerateSingleDocumentSynthesisAsync(selectedDocument);
            
            // Stocker le document et la synthèse pour pouvoir les sauvegarder
            _currentSynthesizedDocument = selectedDocument;
            
            // Afficher la synthèse dans la zone d'aperçu avec formatage
            try
            {
                DocSynthesisPreview.Document = MarkdownFlowDocumentConverter.MarkdownToFlowDocument(synthesis);
            }
            catch
            {
                // En cas d'erreur de conversion, afficher texte brut
                var doc = new FlowDocument();
                doc.Blocks.Add(new Paragraph(new Run(synthesis)));
                DocSynthesisPreview.Document = doc;
            }
            
            // Afficher ET activer le bouton Enregistrer
            SaveSynthesisBtn.Visibility = Visibility.Visible;
            SaveSynthesisBtn.IsEnabled = true;
            
            StatusTextBlock.Text = "✅ Synthèse générée avec succès";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
        }
        catch (Exception ex)
        {
            _currentSynthesizedDocument = null;
            var errorDoc = new FlowDocument();
            var errorPara = new Paragraph(new Run($"❌ Erreur lors de la génération:\n\n{ex.Message}"))
            {
                Foreground = new SolidColorBrush(Colors.Red)
            };
            errorDoc.Blocks.Add(errorPara);
            DocSynthesisPreview.Document = errorDoc;
            
            StatusTextBlock.Text = $"❌ Erreur: {ex.Message}";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
        }
    }
    
    private void SaveSynthesisBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_currentSynthesizedDocument == null || _selectedPatient == null)
        {
            MessageBox.Show("Aucune synthèse à sauvegarder.", "Information",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        
        try
        {
            // CORRECTION: Utiliser PathService pour obtenir le bon chemin (2025/documents/)
            var documentsDir = _pathService.GetDocumentsDirectory(_selectedPatient.NomComplet);
            var syntheseDir = Path.Combine(documentsDir, "syntheses_documents");
            
            if (!Directory.Exists(syntheseDir))
            {
                Directory.CreateDirectory(syntheseDir);
            }
            
            // Générer le nom du fichier
            var originalFileName = Path.GetFileNameWithoutExtension(_currentSynthesizedDocument.FileName);
            var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var syntheseFileName = $"{originalFileName}_synthese_{timestamp}.md";
            var synthesePath = Path.Combine(syntheseDir, syntheseFileName);
            
            // Extraire le texte Markdown du FlowDocument
            var synthesisMarkdown = MarkdownFlowDocumentConverter.FlowDocumentToMarkdown(DocSynthesisPreview.Document);
            
            // Créer le contenu avec métadonnées
            var syntheseContent = $@"---
document_original: {_currentSynthesizedDocument.FileName}
date_synthese: {DateTime.Now:dd/MM/yyyy HH:mm:ss}
patient: {_selectedPatient.NomComplet}
---

{synthesisMarkdown}
";
            
            // Sauvegarder
            File.WriteAllText(synthesePath, syntheseContent, Encoding.UTF8);
            
            // Message de succès
            MessageBox.Show(
                $"✅ Synthèse sauvegardée avec succès !\n\n" +
                $"Fichier : {syntheseFileName}\n" +
                $"Emplacement : documents/syntheses/",
                "Sauvegarde réussie",
                MessageBoxButton.OK,
                MessageBoxImage.Information
            );
            
            StatusTextBlock.Text = $"✅ Synthèse sauvegardée : {syntheseFileName}";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
            
            // Désactiver le bouton Enregistrer (déjà sauvegardé)
            SaveSynthesisBtn.IsEnabled = false;
            SaveSynthesisBtn.Background = new SolidColorBrush(Color.FromRgb(189, 195, 199)); // Gris
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Erreur lors de la sauvegarde:\n\n{ex.Message}", 
                "Erreur", MessageBoxButton.OK, MessageBoxImage.Error);
            
            StatusTextBlock.Text = $"❌ Erreur sauvegarde: {ex.Message}";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
        }
    }
    
    private void CloseSynthesisPreviewBtn_Click(object sender, RoutedEventArgs e)
    {
        // Masquer les boutons et réinitialiser l'aperçu
        ResetSynthesisPreview();
    }
    
    private void DeleteSynthesisBtn_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_currentSynthesisPath) || _currentSynthesizedDocument == null)
        {
            MessageBox.Show("Aucune synthèse à supprimer.", "Information",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        
        var result = MessageBox.Show(
            $"Êtes-vous sûr de vouloir supprimer cette synthèse ?\n\n" +
            $"Document : {_currentSynthesizedDocument.FileName}\n" +
            $"Fichier : {Path.GetFileName(_currentSynthesisPath)}",
            "Confirmer la suppression",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning
        );
        
        if (result != MessageBoxResult.Yes)
            return;
        
        try
        {
            var (success, message) = _documentService.DeleteSynthesis(_currentSynthesisPath);
            
            if (success)
            {
                // Réinitialiser l'aperçu
                ResetSynthesisPreview();
                
                // Réactiver le bouton Synthèse (vert)
                if (DocSynthesisButton != null)
                {
                    DocSynthesisButton.IsEnabled = true;
                    DocSynthesisButton.Background = new SolidColorBrush(Color.FromRgb(76, 175, 80)); // Vert
                }
                
                // Réinitialiser les variables
                _currentSynthesizedDocument = null;
                _currentSynthesisPath = null;
                
                MessageBox.Show("✅ Synthèse supprimée avec succès.", "Succès",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                
                StatusTextBlock.Text = "✅ Synthèse supprimée - Le bouton Synthèse est à nouveau actif";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
            }
            else
            {
                MessageBox.Show($"Erreur lors de la suppression:\n\n{message}", 
                    "Erreur", MessageBoxButton.OK, MessageBoxImage.Error);
                
                StatusTextBlock.Text = $"❌ Erreur suppression: {message}";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Erreur lors de la suppression:\n\n{ex.Message}", 
                "Erreur", MessageBoxButton.OK, MessageBoxImage.Error);
            
            StatusTextBlock.Text = $"❌ Erreur: {ex.Message}";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
        }
    }
    
    // ===== FORMULAIRES =====
    
    private void FormulaireTypeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (FormulaireTypeCombo.SelectedIndex <= 0 || _selectedPatient == null)
        {
            // Aucun formulaire sélectionné ou pas de patient → Tout masquer
            PreremplirFormulaireButton.Visibility = Visibility.Collapsed;
            PreremplirFormulaireButton.IsEnabled = false;
            OuvrirModelePAIButton.Visibility = Visibility.Collapsed;
            OuvrirModelePAIButton.IsEnabled = false;
            return;
        }
        
        var selectedItem = FormulaireTypeCombo.SelectedItem as ComboBoxItem;
        if (selectedItem?.Tag is string formulaireType)
        {
            if (formulaireType == "PAI")
            {
                // PAI sélectionné → Afficher bouton "Ouvrir modèle", masquer bouton IA
                PreremplirFormulaireButton.Visibility = Visibility.Collapsed;
                PreremplirFormulaireButton.IsEnabled = false;
                
                OuvrirModelePAIButton.Visibility = Visibility.Visible;
                OuvrirModelePAIButton.IsEnabled = true;
                
                StatusTextBlock.Text = "🏫 PAI sélectionné - Cliquez pour ouvrir le modèle PDF";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
            }
            else if (formulaireType == "MDPH")
            {
                // MDPH sélectionné → Afficher bouton IA, masquer bouton Ouvrir
                OuvrirModelePAIButton.Visibility = Visibility.Collapsed;
                OuvrirModelePAIButton.IsEnabled = false;
                
                PreremplirFormulaireButton.Visibility = Visibility.Visible;
                PreremplirFormulaireButton.IsEnabled = true;
                
                StatusTextBlock.Text = "📋 MDPH sélectionné - Cliquez sur 'Pré-remplir avec l'IA' pour générer";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Blue);
            }
        }
    }
    
    private async void PreremplirFormulaireButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedPatient == null)
        {
            MessageBox.Show("Veuillez d'abord sélectionner un patient.", "Information",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        
        if (FormulaireTypeCombo.SelectedIndex <= 0)
        {
            MessageBox.Show("Veuillez sélectionner un type de formulaire.", "Information",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        
        var selectedItem = FormulaireTypeCombo.SelectedItem as ComboBoxItem;
        if (selectedItem?.Tag is not string formulaireType)
            return;
        
        try
        {
            // Désactiver le bouton pendant la génération
            PreremplirFormulaireButton.IsEnabled = false;
            PreremplirFormulaireButton.Content = "⏳ Génération en cours...";
            
            StatusTextBlock.Text = $"⏳ Génération IA du formulaire {formulaireType} en cours...";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Blue);
            
            var metadata = _patientIndex.GetMetadata(_selectedPatient.Id);
            if (metadata == null)
            {
                MessageBox.Show("Impossible de récupérer les métadonnées du patient.", "Erreur",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            
            // Générer toutes les sections avec l'IA
            var sections = await _formulaireService.GenerateAllSections(metadata);
            
            if (sections == null || sections.Count == 0)
            {
                MessageBox.Show("Erreur lors de la génération des sections.", "Erreur",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            
            // Construire le document Markdown complet
            var markdownContent = new StringBuilder();
            markdownContent.AppendLine($"# Formulaire {formulaireType} - {metadata.Prenom} {metadata.Nom}");
            markdownContent.AppendLine();
            markdownContent.AppendLine($"**Date de génération :** {DateTime.Now:dd/MM/yyyy HH:mm}");
            markdownContent.AppendLine();
            markdownContent.AppendLine("---");
            markdownContent.AppendLine();
            
            // Ajouter chaque section
            if (sections.ContainsKey("pathologie"))
            {
                markdownContent.AppendLine("## 📋 PATHOLOGIE MOTIVANT LA DEMANDE");
                markdownContent.AppendLine();
                markdownContent.AppendLine(sections["pathologie"]);
                markdownContent.AppendLine();
            }
            
            if (sections.ContainsKey("histoire"))
            {
                markdownContent.AppendLine("## 📖 HISTOIRE DE LA PATHOLOGIE");
                markdownContent.AppendLine();
                markdownContent.AppendLine(sections["histoire"]);
                markdownContent.AppendLine();
            }
            
            if (sections.ContainsKey("clinique"))
            {
                markdownContent.AppendLine("## 🩺 DESCRIPTION CLINIQUE ACTUELLE");
                markdownContent.AppendLine();
                markdownContent.AppendLine(sections["clinique"]);
                markdownContent.AppendLine();
            }
            
            if (sections.ContainsKey("traitements"))
            {
                markdownContent.AppendLine("## 💊 TRAITEMENTS ET PRISES EN CHARGE");
                markdownContent.AppendLine();
                markdownContent.AppendLine(sections["traitements"]);
                markdownContent.AppendLine();
            }
            
            if (sections.ContainsKey("mobilite"))
            {
                markdownContent.AppendLine("## 🚶 RETENTISSEMENT FONCTIONNEL - MOBILITÉ");
                markdownContent.AppendLine();
                markdownContent.AppendLine(sections["mobilite"]);
                markdownContent.AppendLine();
            }
            
            if (sections.ContainsKey("communication"))
            {
                markdownContent.AppendLine("## 💬 RETENTISSEMENT FONCTIONNEL - COMMUNICATION");
                markdownContent.AppendLine();
                markdownContent.AppendLine(sections["communication"]);
                markdownContent.AppendLine();
            }
            
            if (sections.ContainsKey("cognition"))
            {
                markdownContent.AppendLine("## 🧠 RETENTISSEMENT FONCTIONNEL - COGNITION");
                markdownContent.AppendLine();
                markdownContent.AppendLine(sections["cognition"]);
                markdownContent.AppendLine();
            }
            
            if (sections.ContainsKey("autonomie"))
            {
                markdownContent.AppendLine("## 🛁 RETENTISSEMENT FONCTIONNEL - ENTRETIEN PERSONNEL");
                markdownContent.AppendLine();
                markdownContent.AppendLine(sections["autonomie"]);
                markdownContent.AppendLine();
            }
            
            if (sections.ContainsKey("vieQuotidienne"))
            {
                markdownContent.AppendLine("## 🏠 RETENTISSEMENT FONCTIONNEL - VIE QUOTIDIENNE");
                markdownContent.AppendLine();
                markdownContent.AppendLine(sections["vieQuotidienne"]);
                markdownContent.AppendLine();
            }
            
            if (sections.ContainsKey("socialScolaire"))
            {
                markdownContent.AppendLine("## 🏫 RETENTISSEMENT SUR VIE SOCIALE ET SCOLAIRE");
                markdownContent.AppendLine();
                markdownContent.AppendLine(sections["socialScolaire"]);
                markdownContent.AppendLine();
            }
            
            if (sections.ContainsKey("remarques"))
            {
                markdownContent.AppendLine("## 📝 REMARQUES OU OBSERVATIONS COMPLÉMENTAIRES");
                markdownContent.AppendLine();
                markdownContent.AppendLine(sections["remarques"]);
                markdownContent.AppendLine();
            }
            
            var finalMarkdown = markdownContent.ToString();
            
            // Sauvegarder le formulaire dans le dossier patient
            var formulairesDir = Path.Combine(_selectedPatient.DirectoryPath, "formulaires");
            if (!Directory.Exists(formulairesDir))
            {
                Directory.CreateDirectory(formulairesDir);
            }
            
            var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var fileName = $"{formulaireType}_{timestamp}.md";
            var filePath = Path.Combine(formulairesDir, fileName);
            
            File.WriteAllText(filePath, finalMarkdown, Encoding.UTF8);
            
            // Exporter en DOCX
            var (exportSuccess, exportMessage, docxPath) = _letterService.ExportToDocx(
                _selectedPatient.NomComplet,
                finalMarkdown,
                filePath
            );
            
            if (exportSuccess && !string.IsNullOrEmpty(docxPath))
            {
                var result = MessageBox.Show(
                    $"✅ Formulaire {formulaireType} généré avec succès !\n\n" +
                    $"📄 Fichier : {fileName}\n" +
                    $"📁 Emplacement : formulaires/\n\n" +
                    $"Voulez-vous ouvrir le document maintenant ?",
                    "Génération réussie",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information
                );
                
                if (result == MessageBoxResult.Yes && File.Exists(docxPath))
                {
                    var psi = new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = docxPath,
                        UseShellExecute = true
                    };
                    System.Diagnostics.Process.Start(psi);
                }
                
                StatusTextBlock.Text = $"✅ Formulaire {formulaireType} généré et exporté en DOCX";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
            }
            else
            {
                MessageBox.Show(
                    $"⚠️ Formulaire généré mais erreur lors de l'export DOCX :\n\n{exportMessage}",
                    "Avertissement",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning
                );
                
                StatusTextBlock.Text = $"⚠️ Formulaire généré mais erreur export DOCX";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Erreur lors de la génération du formulaire :\n\n{ex.Message}",
                "Erreur",
                MessageBoxButton.OK,
                MessageBoxImage.Error
            );
            
            StatusTextBlock.Text = $"❌ Erreur : {ex.Message}";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
        }
        finally
        {
            // Réactiver le bouton
            PreremplirFormulaireButton.IsEnabled = true;
            PreremplirFormulaireButton.Content = "🤖 Pré-remplir avec l'IA";
        }
    }
    
    /// <summary>
    /// Charge la liste des formulaires sauvegardés du patient
    /// </summary>
    private void LoadPatientFormulaires()
    {
        if (_selectedPatient == null)
        {
            FormulairesList.ItemsSource = null;
            FormulairesCountLabel.Text = "0 formulaires";
            return;
        }
        
        try
        {
            var formulairesDir = Path.Combine(_selectedPatient.DirectoryPath, "formulaires");
            
            if (!Directory.Exists(formulairesDir))
            {
                FormulairesList.ItemsSource = null;
                FormulairesCountLabel.Text = "0 formulaires";
                return;
            }
            
            // Récupérer tous les fichiers PDF et DOCX
            var pdfFiles = Directory.GetFiles(formulairesDir, "*.pdf", SearchOption.TopDirectoryOnly);
            var docxFiles = Directory.GetFiles(formulairesDir, "*.docx", SearchOption.TopDirectoryOnly);
            
            var formulaires = new List<object>();
            
            // Traiter les PDF
            foreach (var pdfPath in pdfFiles)
            {
                var fileName = Path.GetFileName(pdfPath);
                var fileInfo = new FileInfo(pdfPath);
                
                // Détecter le type (PAI ou MDPH)
                string typeLabel;
                if (fileName.StartsWith("PAI_", StringComparison.OrdinalIgnoreCase))
                {
                    typeLabel = "🏫 PAI";
                }
                else if (fileName.StartsWith("MDPH_", StringComparison.OrdinalIgnoreCase))
                {
                    typeLabel = "📋 MDPH";
                }
                else
                {
                    typeLabel = "📄 Autre";
                }
                
                formulaires.Add(new
                {
                    TypeLabel = typeLabel,
                    DateLabel = fileInfo.LastWriteTime.ToString("dd/MM/yyyy HH:mm"),
                    FileName = fileName,
                    FilePath = pdfPath,
                    Date = fileInfo.LastWriteTime
                });
            }
            
            // Traiter les DOCX
            foreach (var docxPath in docxFiles)
            {
                var fileName = Path.GetFileName(docxPath);
                var fileInfo = new FileInfo(docxPath);
                
                // Détecter le type
                string typeLabel;
                if (fileName.StartsWith("PAI_", StringComparison.OrdinalIgnoreCase))
                {
                    typeLabel = "🏫 PAI";
                }
                else if (fileName.StartsWith("MDPH_", StringComparison.OrdinalIgnoreCase))
                {
                    typeLabel = "📋 MDPH";
                }
                else
                {
                    typeLabel = "📄 Autre";
                }
                
                formulaires.Add(new
                {
                    TypeLabel = typeLabel,
                    DateLabel = fileInfo.LastWriteTime.ToString("dd/MM/yyyy HH:mm"),
                    FileName = fileName,
                    FilePath = docxPath,
                    Date = fileInfo.LastWriteTime
                });
            }
            
            // Trier par date décroissante
            var sortedFormulaires = formulaires.OrderByDescending(f => 
                f.GetType().GetProperty("Date")?.GetValue(f) as DateTime?
            ).ToList();
            
            FormulairesList.ItemsSource = sortedFormulaires;
            
            // Mettre à jour le compteur
            var count = sortedFormulaires.Count;
            FormulairesCountLabel.Text = count == 0 ? "0 formulaires" :
                                        count == 1 ? "1 formulaire" :
                                        $"{count} formulaires";
        }
        catch (Exception ex)
        {
            StatusTextBlock.Text = $"❌ Erreur chargement formulaires: {ex.Message}";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
            FormulairesList.ItemsSource = null;
            FormulairesCountLabel.Text = "0 formulaires";
        }
    }
    
    /// <summary>
    /// Gestionnaire du double-clic sur un formulaire pour l'ouvrir
    /// </summary>
    private void FormulairesList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (FormulairesList.SelectedItem == null)
            return;
        
        var item = FormulairesList.SelectedItem;
        var filePathProp = item.GetType().GetProperty("FilePath");
        
        if (filePathProp != null)
        {
            var filePath = filePathProp.GetValue(item) as string;
            
            if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
            {
                try
                {
                    var psi = new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = filePath,
                        UseShellExecute = true
                    };
                    System.Diagnostics.Process.Start(psi);
                    
                    StatusTextBlock.Text = $"📄 Formulaire ouvert : {Path.GetFileName(filePath)}";
                    StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Erreur ouverture : {ex.Message}", "Erreur", 
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            else
            {
                MessageBox.Show("Fichier introuvable.", "Erreur", 
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }
    
    /// <summary>
    /// Gestionnaire de sélection pour activer/désactiver le bouton Supprimer et afficher la synthèse
    /// </summary>
    private void FormulairesList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        SupprimerFormulaireButton.IsEnabled = FormulairesList.SelectedItem != null;
        
        if (FormulairesList.SelectedItem == null || _selectedPatient == null)
        {
            return;
        }
        
        var item = FormulairesList.SelectedItem;
        var filePathProp = item.GetType().GetProperty("FilePath");
        
        if (filePathProp != null)
        {
            var filePath = filePathProp.GetValue(item) as string;
            
            if (!string.IsNullOrEmpty(filePath))
            {
                // Chercher le fichier .json correspondant
                var jsonPath = Path.ChangeExtension(filePath, ".json");
                
                if (File.Exists(jsonPath))
                {
                    try
                    {
                        // Charger et désérialiser le JSON
                        var jsonContent = File.ReadAllText(jsonPath);
                        var synthesis = System.Text.Json.JsonSerializer.Deserialize<PAISynthesis>(jsonContent);
                        
                        if (synthesis != null)
                        {
                            // Construire la synthèse formatée avec emojis et formatage
                            var synthesisText = $"📋 SYNTHÈSE PAI\n\n" +
                                              $"📄 Fichier : {Path.GetFileName(filePath)}\n" +
                                              $"📅 Date de création : {synthesis.DateCreation:dd/MM/yyyy HH:mm}\n" +
                                              $"👤 Patient : {synthesis.Patient}\n\n" +
                                              $"🎯 Motif du PAI :\n\n" +
                                              $"{synthesis.Motif}\n\n" +
                                              $"━━━━━━━━━━━━━━━━━━━━━━━━━\n\n" +
                                              $"💡 Note : Double-cliquez sur le formulaire dans la liste pour l'ouvrir dans votre lecteur PDF.";
                            
                            // Afficher dans le TextBlock d'aperçu
                            if (FormulaireSynthesisPreview != null)
                            {
                                FormulaireSynthesisPreview.Text = synthesisText;
                                FormulaireSynthesisPreview.Foreground = new SolidColorBrush(Colors.Black);
                                FormulaireSynthesisPreview.FontWeight = FontWeights.Normal;
                                
                                StatusTextBlock.Text = $"✓ Synthèse PAI affichée - Motif : {synthesis.Motif}";
                                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Blue);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        StatusTextBlock.Text = $"⚠️ Erreur lecture synthèse : {ex.Message}";
                        StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
                    }
                }
                else
                {
                    // Pas de synthèse disponible
                    StatusTextBlock.Text = "⚠️ Aucune synthèse disponible pour ce formulaire";
                    StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
                }
            }
        }
    }
    
    /// <summary>
    /// Supprime un formulaire sélectionné
    /// </summary>
    private void SupprimerFormulaireButton_Click(object sender, RoutedEventArgs e)
    {
        if (FormulairesList.SelectedItem == null)
        {
            MessageBox.Show("Veuillez sélectionner un formulaire à supprimer.", "Information",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        
        var item = FormulairesList.SelectedItem;
        var filePathProp = item.GetType().GetProperty("FilePath");
        var fileNameProp = item.GetType().GetProperty("FileName");
        
        if (filePathProp != null && fileNameProp != null)
        {
            var filePath = filePathProp.GetValue(item) as string;
            var fileName = fileNameProp.GetValue(item) as string;
            
            if (string.IsNullOrEmpty(filePath))
                return;
            
            var result = MessageBox.Show(
                $"Êtes-vous sûr de vouloir supprimer ce formulaire ?\n\n{fileName}",
                "Confirmer la suppression",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning
            );
            
            if (result == MessageBoxResult.Yes)
            {
                try
                {
                    // Supprimer le fichier
                    if (File.Exists(filePath))
                    {
                        File.Delete(filePath);
                    }
                    
                    // Si c'est un PDF, chercher le .md correspondant et le supprimer aussi
                    if (filePath.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                    {
                        var mdPath = Path.ChangeExtension(filePath, ".md");
                        if (File.Exists(mdPath))
                        {
                            File.Delete(mdPath);
                        }
                    }
                    
                    // Si c'est un DOCX, chercher le .md correspondant et le supprimer aussi
                    if (filePath.EndsWith(".docx", StringComparison.OrdinalIgnoreCase))
                    {
                        var mdPath = Path.ChangeExtension(filePath, ".md");
                        if (File.Exists(mdPath))
                        {
                            File.Delete(mdPath);
                        }
                    }
                    
                    StatusTextBlock.Text = "✅ Formulaire supprimé";
                    StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
                    
                    // Recharger la liste
                    LoadPatientFormulaires();
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Erreur suppression : {ex.Message}", "Erreur", 
                        MessageBoxButton.OK, MessageBoxImage.Error);
                    
                    StatusTextBlock.Text = $"❌ Erreur : {ex.Message}";
                    StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
                }
            }
        }
    }
    
    private void OuvrirModelePAIButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedPatient == null)
        {
            MessageBox.Show(
                "Veuillez d'abord sélectionner un patient.",
                "Aucun patient sélectionné",
                MessageBoxButton.OK,
                MessageBoxImage.Warning
            );
            return;
        }
        
        try
        {
            // Construire le chemin vers le PDF modèle
            var appDirectory = AppDomain.CurrentDomain.BaseDirectory;
            var paiModelPath = Path.Combine(appDirectory, "Assets", "Formulaires", "Dossier PAI.pdf");
            
            // Vérifier que le fichier modèle existe
            if (!File.Exists(paiModelPath))
            {
                MessageBox.Show(
                    $"Le modèle PAI est introuvable :\n\n{paiModelPath}\n\n" +
                    "Veuillez vérifier que le fichier existe dans le dossier Assets/Formulaires/",
                    "Fichier introuvable",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error
                );
                
                StatusTextBlock.Text = "❌ Modèle PAI introuvable";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
                return;
            }
            
            // Créer le dossier formulaires dans le dossier du patient
            var formulairesDir = Path.Combine(_selectedPatient.DirectoryPath, "formulaires");
            if (!Directory.Exists(formulairesDir))
            {
                Directory.CreateDirectory(formulairesDir);
            }
            
            // Générer le nom du fichier avec timestamp
            var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var paiFileName = $"PAI_{_selectedPatient.Prenom}_{_selectedPatient.Nom}_{timestamp}.pdf";
            var paiDestPath = Path.Combine(formulairesDir, paiFileName);
            
            // Copier le modèle vers le dossier du patient
            File.Copy(paiModelPath, paiDestPath, overwrite: false);
            
            // Ouvrir le PDF copié avec le lecteur par défaut
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = paiDestPath,
                UseShellExecute = true
            };
            System.Diagnostics.Process.Start(psi);
            
            // NOUVEAU : Ouvrir le dialogue pour renseigner le motif du PAI
            var motifDialog = new PAIMotifDialog();
            motifDialog.Owner = this;
            
            if (motifDialog.ShowDialog() == true && !string.IsNullOrEmpty(motifDialog.Motif))
            {
                // Créer et sauvegarder la synthèse en JSON
                var synthesis = new PAISynthesis
                {
                    Type = "PAI",
                    DateCreation = DateTime.Now,
                    Patient = _selectedPatient.NomComplet,
                    Motif = motifDialog.Motif,
                    FileName = paiFileName
                };
                
                // Sauvegarder le JSON à côté du PDF
                var jsonPath = Path.ChangeExtension(paiDestPath, ".json");
                var jsonContent = System.Text.Json.JsonSerializer.Serialize(synthesis, new System.Text.Json.JsonSerializerOptions
                {
                    WriteIndented = true
                });
                File.WriteAllText(jsonPath, jsonContent, Encoding.UTF8);
                
                StatusTextBlock.Text = $"✅ PAI créé avec motif : {motifDialog.Motif}";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
            }
            else
            {
                // L'utilisateur a annulé ou n'a pas renseigné de motif
                StatusTextBlock.Text = $"⚠️ PAI créé sans motif enregistré";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
            }
            
            // Rafraîchir la liste des formulaires
            LoadPatientFormulaires();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Erreur lors de la création du formulaire PAI :\n\n{ex.Message}",
                "Erreur",
                MessageBoxButton.OK,
                MessageBoxImage.Error
            );
            
            StatusTextBlock.Text = $"❌ Erreur : {ex.Message}";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
        }
    }
    
    private void OpenDropWindowButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedPatient == null)
        {
            MessageBox.Show("Veuillez d'abord sélectionner un patient.", "Information",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        
        try
        {
            var dropWindow = new Dialogs.DocumentDropWindow(
                _selectedPatient.NomComplet,
                _selectedPatient.DirectoryPath,
                _documentService,
                () => LoadPatientDocuments() // Callback pour rafraîchir la liste
            );
            
            dropWindow.Show();
            
            StatusTextBlock.Text = "🪟 Fenêtre drag & drop ouverte - Vous pouvez minimiser l'application principale";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Blue);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Erreur lors de l'ouverture de la fenêtre:\n\n{ex.Message}", 
                "Erreur", MessageBoxButton.OK, MessageBoxImage.Error);
            
            StatusTextBlock.Text = $"❌ Erreur: {ex.Message}";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
        }
    }
    
    #endregion
    
    // ===== ORDONNANCES IDE =====
    
    /// <summary>
    /// Ouvre le dialogue pour créer une ordonnance IDE
    /// </summary>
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

/// <summary>
/// Classe pour l'affichage des patients dans le panneau/DataGrid
/// </summary>
public class PatientDisplayInfo
{
    public PatientIndexEntry Patient { get; set; } = null!;
    public string NomComplet => Patient.NomComplet;
    public string AgeDisplay { get; set; } = string.Empty;
    public string LastConsultDisplay { get; set; } = string.Empty;
    public string CreationDisplay { get; set; } = string.Empty;
    public DateTime? LastConsultDate { get; set; }
    public DateTime CreationDate { get; set; }
}
