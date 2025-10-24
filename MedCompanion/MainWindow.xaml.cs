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
    private readonly IntentDetectionService _intentService;
    private readonly TemplateExtractorService _templateExtractor;
    private readonly TemplateManagerService _templateManager;
    private readonly AttestationService _attestationService;
    private readonly FormulaireAssistantService _formulaireService;
    private readonly OrdonnanceService _ordonnanceService;
    private readonly SynthesisService _synthesisService;
    private readonly AppSettings _settings;
    
    // ViewModels MVVM (propriété publique pour binding XAML)
    public ViewModels.PatientSearchViewModel PatientSearchViewModel { get; }
    
    private PatientIndexEntry? _selectedPatient;
    private IntentDetectionResult? _currentSuggestion;
    private List<PatientIndexEntry> _currentSuggestions = new();
    private int _selectedSuggestionIndex = -1;
    private string? _currentEditingFilePath;
    private bool _isCurrentContentLetter = false;
    private bool _isConsultationMode = false;
    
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
        _openAIService = new OpenAIService();
        _storageService = new StorageService();
        _contextLoader = new ContextLoader(_storageService);
        _parsingService = new ParsingService();
        _patientIndex = new PatientIndexService();
        _letterService = new LetterService(_openAIService, _contextLoader, _storageService);
        _intentService = new IntentDetectionService();
        _templateExtractor = new TemplateExtractorService(_openAIService);
        _templateManager = new TemplateManagerService();
        _attestationService = new AttestationService(_storageService, _letterService, _openAIService);
        _formulaireService = new FormulaireAssistantService(_openAIService);
        _ordonnanceService = new OrdonnanceService(_letterService, _storageService);
        _synthesisService = new SynthesisService(_openAIService, _storageService, _contextLoader);
        
        // Initialiser le ViewModel de recherche patient
        PatientSearchViewModel = new ViewModels.PatientSearchViewModel(_patientIndex);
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
                }
                else
                {
                    StatusTextBlock.Text = $"❌ {message}";
                    StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
                }
            }
        };
        
        // Configurer le DataContext de la fenêtre pour le binding XAML
        this.DataContext = this;
        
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
        
        // OBSOLETE: SuggestList.SelectionChanged - Remplacé par binding MVVM sur SelectedSuggestionIndex
        SuggestList.MouseDoubleClick += SuggestList_MouseDoubleClick;
        SuggestList.KeyDown += SuggestList_KeyDown;
        
        ValidateBtn.Click += ValidateBtn_Click;
        AnalysePromptsBtn.Click += AnalysePromptsBtn_Click;
        OpenPatientFolderBtn.Click += OpenPatientFolderBtn_Click;
        
        NotesList.SelectionChanged += NotesList_SelectionChanged;
        // RichTextBox n'a pas besoin de TextChanged pour activer le bouton
        
        LettersList.SelectionChanged += LettersList_SelectionChanged;
        LettersList.MouseDoubleClick += LettersList_MouseDoubleClick;
        
        ChatInput.KeyDown += ChatInput_KeyDown;
        ChatInput.TextChanged += ChatInput_TextChanged;
        ChatSendBtn.Click += ChatSendBtn_Click;
        
        // Suggestion intelligente
        CloseSuggestionBtn.Click += CloseSuggestionBtn_Click;
        ChooseTemplateBtn.Click += ChooseTemplateBtn_Click;
        IgnoreSuggestionBtn.Click += IgnoreSuggestionBtn_Click;
        
        // Échanges sauvegardés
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
    
    // ===== COURRIER TYPE =====
    
    private async void TemplateLetterCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (TemplateLetterCombo.SelectedIndex <= 0)
        {
            // "-- Sélectionner un modèle --" est sélectionné, ne rien faire
            return;
        }
        
        try
        {
            var selectedItem = TemplateLetterCombo.SelectedItem as ComboBoxItem;
            if (selectedItem == null)
                return;
                
            var templateName = selectedItem.Content as string;
            if (string.IsNullOrEmpty(templateName) || !_letterTemplates.ContainsKey(templateName))
                return;
            
            // Récupérer le modèle brut
            var templateMarkdown = _letterTemplates[templateName];
            
            // Basculer vers l'onglet Courriers
            AssistantTabControl.SelectedIndex = 1;
            
            // Afficher IMMÉDIATEMENT le modèle brut (état provisoire)
            LetterEditText.IsReadOnly = false;
            LetterEditText.Background = new SolidColorBrush(Colors.White);
            LetterEditText.Document = MarkdownFlowDocumentConverter.MarkdownToFlowDocument(templateMarkdown);
            
            // Réinitialiser le fichier (nouveau document)
            _currentEditingFilePath = null;
            
            // Masquer boutons Modifier/Supprimer, activer Sauvegarder
            ModifierLetterButton.Visibility = Visibility.Collapsed;
            SupprimerLetterButton.Visibility = Visibility.Collapsed;
            ImprimerLetterButton.Visibility = Visibility.Collapsed;
            SauvegarderLetterButton.IsEnabled = true;
            
            // Si toggle activé ET patient sélectionné → Adapter avec IA
            if (AutoAdaptAIToggle.IsChecked == true && _selectedPatient != null)
            {
                StatusTextBlock.Text = "⏳ Adaptation IA en cours...";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
                
                // Désactiver ComboBox ET bouton de sauvegarde pendant génération
                TemplateLetterCombo.IsEnabled = false;
                SauvegarderLetterButton.IsEnabled = false;
                SauvegarderLetterButton.Background = new SolidColorBrush(Color.FromRgb(189, 195, 199)); // Gris
                
                try
                {
                    // Récupérer les métadonnées patient (nom, prénom, age, école, classe...)
                    var patientMetadata = _patientIndex.GetMetadata(_selectedPatient.Id);
                    
                    // ÉTAPE 1 : Lancer l'adaptation IA D'ABORD (sans dialogue)
                    var (success, adaptedMarkdown, error) = await _letterService.AdaptTemplateWithAIAsync(
                        _selectedPatient.NomComplet,
                        templateName,
                        templateMarkdown
                    );
                    
                    if (success && !string.IsNullOrEmpty(adaptedMarkdown))
                    {
                        // Afficher le résultat adapté
                        try
                        {
                            var newDocument = MarkdownFlowDocumentConverter.MarkdownToFlowDocument(adaptedMarkdown);
                            LetterEditText.Document = newDocument;
                        }
                        catch (Exception displayEx)
                        {
                            StatusTextBlock.Text = $"⚠️ Erreur affichage, texte brut affiché : {displayEx.Message}";
                            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
                            
                            var fallbackDoc = new FlowDocument();
                            fallbackDoc.Blocks.Add(new Paragraph(new Run(adaptedMarkdown)));
                            LetterEditText.Document = fallbackDoc;
                        }
                        
                        // ÉTAPE 2 : Détecter les informations manquantes APRÈS adaptation IA
                        var (hasMissing, missingFields, availableInfo) = _letterService.DetectMissingInfo(
                            templateName, 
                            adaptedMarkdown,  // Sur le markdown ADAPTÉ par l'IA
                            patientMetadata
                        );
                        
                        // ÉTAPE 3 : Si des infos manquent → Ouvrir dialogue
                        if (hasMissing)
                        {
                            StatusTextBlock.Text = "❓ Informations manquantes...";
                            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
                            
                            var dialog = new MissingInfoDialog(missingFields);
                            dialog.Owner = this;
                            
                            if (dialog.ShowDialog() == true && dialog.CollectedInfo != null)
                            {
                                // FUSIONNER infos disponibles (École/Classe depuis metadata) + infos collectées
                                var allInfo = new Dictionary<string, string>(availableInfo);
                                foreach (var kvp in dialog.CollectedInfo)
                                {
                                    allInfo[kvp.Key] = kvp.Value;
                                }
                                
                                // Relancer adaptation avec infos complètes
                                StatusTextBlock.Text = "⏳ Ré-adaptation avec infos complètes...";
                                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Blue);
                                
                                var (success2, updatedMarkdown, error2) = 
                                    await _letterService.AdaptTemplateWithMissingInfoAsync(
                                        _selectedPatient.NomComplet,
                                        templateName,
                                        templateMarkdown,
                                        allInfo  // Toutes les infos fusionnées
                                    );
                                
                                if (success2 && !string.IsNullOrEmpty(updatedMarkdown))
                                {
                                    LetterEditText.Document = MarkdownFlowDocumentConverter
                                        .MarkdownToFlowDocument(updatedMarkdown);
                                    
                                    // Réactiver le bouton de sauvegarde en VERT
                                    SauvegarderLetterButton.IsEnabled = true;
                                    SauvegarderLetterButton.Background = new SolidColorBrush(Color.FromRgb(39, 174, 96)); // Vert
                                    
                                    StatusTextBlock.Text = "✅ Courrier complété avec toutes les informations";
                                    StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
                                }
                                else
                                {
                                    // Ré-adaptation échouée → Réactiver quand même en vert
                                    SauvegarderLetterButton.IsEnabled = true;
                                    SauvegarderLetterButton.Background = new SolidColorBrush(Color.FromRgb(39, 174, 96)); // Vert
                                    
                                    StatusTextBlock.Text = $"⚠️ Erreur ré-adaptation : {error2}";
                                    StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
                                }
                            }
                            else
                            {
                                // Utilisateur a annulé → Garder version avec placeholders
                                // Réactiver le bouton de sauvegarde en VERT quand même
                                SauvegarderLetterButton.IsEnabled = true;
                                SauvegarderLetterButton.Background = new SolidColorBrush(Color.FromRgb(39, 174, 96)); // Vert
                                
                                StatusTextBlock.Text = "⚠️ Infos manquantes - Complétez manuellement les placeholders";
                                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
                            }
                        }
                        else
                        {
                            // Pas d'infos manquantes OU seulement optionnelles
                            // Réactiver le bouton de sauvegarde en VERT
                            SauvegarderLetterButton.IsEnabled = true;
                            SauvegarderLetterButton.Background = new SolidColorBrush(Color.FromRgb(39, 174, 96)); // Vert
                            
                            StatusTextBlock.Text = "✅ Adaptation IA terminée - Vous pouvez modifier puis sauvegarder";
                            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
                        }
                    }
                    else
                    {
                        // Adaptation échouée → Réactiver bouton en vert quand même
                        SauvegarderLetterButton.IsEnabled = true;
                        SauvegarderLetterButton.Background = new SolidColorBrush(Color.FromRgb(39, 174, 96)); // Vert
                        
                        // Garder le modèle brut en cas d'échec
                        StatusTextBlock.Text = $"⚠️ Adaptation échouée - Modèle brut affiché : {error}";
                        StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
                    }
                }
                catch (Exception adaptEx)
                {
                    // En cas d'erreur, garder le modèle brut
                    StatusTextBlock.Text = $"⚠️ Erreur adaptation IA - Modèle brut affiché : {adaptEx.Message}";
                    StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
                }
                finally
                {
                    // Réactiver le ComboBox
                    TemplateLetterCombo.IsEnabled = true;
                }
            }
            else if (AutoAdaptAIToggle.IsChecked == true && _selectedPatient == null)
            {
                // Toggle activé mais pas de patient
                StatusTextBlock.Text = "⚠️ Modèle brut affiché - Sélectionnez un patient pour l'adaptation IA";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
            }
            else
            {
                // Toggle désactivé - modèle brut uniquement
                StatusTextBlock.Text = $"📝 Modèle '{templateName}' chargé - Modifiez-le puis sauvegardez";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Blue);
            }
            
            // Remettre le ComboBox sur "-- Sélectionner un modèle --"
            TemplateLetterCombo.SelectedIndex = 0;
        }
        catch (Exception ex)
        {
            StatusTextBlock.Text = $"❌ Erreur chargement modèle: {ex.Message}";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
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
                    StructuredNoteText.Document = new FlowDocument();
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
    
    private void OnSearchBoxPaste(object sender, DataObjectPastingEventArgs e)
    {
        // Vérifier si le presse-papiers contient du texte
        if (e.DataObject.GetDataPresent(DataFormats.UnicodeText))
        {
            // Récupérer uniquement le texte brut (pas HTML, pas RTF)
            var text = e.DataObject.GetData(DataFormats.UnicodeText) as string;
            
            // Annuler le collage par défaut qui pourrait inclure du formatage
            e.CancelCommand();
            
            // Insérer le texte brut manuellement
            if (!string.IsNullOrEmpty(text))
            {
                // Obtenir la position actuelle du curseur
                int caretIndex = SearchBox.CaretIndex;
                
                // Insérer le texte à la position du curseur
                SearchBox.Text = SearchBox.Text.Insert(caretIndex, text);
                
                // Repositionner le curseur après le texte inséré
                SearchBox.CaretIndex = caretIndex + text.Length;
            }
        }
    }
    
    // OBSOLETE: Remplacé par PatientSearchViewModel.OnSearchTextChanged via binding XAML
    // Cette méthode n'est plus appelée car SearchBox.Text est bindé au ViewModel
    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        // Nettoyage agressif du texte : supprimer tous les caractères de contrôle,
        // espaces insécables, zero-width spaces, et remplacer espaces multiples par un seul
        var rawText = SearchBox.Text ?? "";
        var query = System.Text.RegularExpressions.Regex.Replace(rawText, @"[\s\u00A0\u200B\u200C\u200D\uFEFF]+", " ").Trim();
        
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

    // OBSOLETE: Remplacé par PatientSearchViewModel.SelectedSuggestionIndex via binding XAML
    // Cette méthode n'est plus nécessaire car la sélection est gérée par le ViewModel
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

    // OBSOLETE: Remplacé par PatientSearchViewModel.ValidateCommand via binding Command XAML
    // Cette méthode n'est plus appelée car ValidateBtn utilise Command binding
    private void ValidateBtn_Click(object sender, RoutedEventArgs e)
    {
        if (SuggestList.SelectedItem != null)
        {
            HandleSuggestionSelection(SuggestList.SelectedItem);
        }
    }
    
    private void CreatePatientBorder_Click(object sender, MouseButtonEventArgs e)
    {
        PatientSearchViewModel?.CreatePatientCommand?.Execute(PatientSearchViewModel?.SearchText);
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
        }
    
    // ===== DÉTECTION D'INTENTS INTELLIGENTE =====
    
    private void ChatInput_TextChanged(object sender, TextChangedEventArgs e)
    {
        var text = ChatInput.Text;
        
        // Détection uniquement si 8+ caractères ET patient sélectionné
        if (text.Length >= 8 && _selectedPatient != null)
        {
            var result = _intentService.DetectIntent(text);
            
            // Si "courrier" est détecté → Ouvrir immédiatement le sélecteur
            if (result.Type == IntentType.LetterRequest)
            {
                // Ouvrir le dialogue de sélection IMMÉDIATEMENT
                OpenTemplateSelector();
                
                // Vider le champ de saisie pour éviter une nouvelle détection
                ChatInput.Text = string.Empty;
            }
            else
            {
                HideSuggestionBanner();
            }
        }
        else
        {
            HideSuggestionBanner();
        }
    }
    
    private void ShowSuggestionBanner(IntentDetectionResult result)
    {
        _currentSuggestion = result;
        
        // Vérifications de sécurité
        if (SuggestionExplanation == null || SuggestionBanner == null)
        {
            System.Diagnostics.Debug.WriteLine("[WARNING] SuggestionExplanation or SuggestionBanner is null");
            return;
        }
        
        // Mettre à jour le texte d'explication
        SuggestionExplanation.Text = result.ExplanationText;
        
        // Afficher la suggestion
        SuggestionBanner.Visibility = Visibility.Visible;
    }
    
    private void HideSuggestionBanner()
    {
        // Vérification de sécurité
        if (SuggestionBanner == null)
        {
            System.Diagnostics.Debug.WriteLine("[WARNING] SuggestionBanner is null in HideSuggestionBanner");
            _currentSuggestion = null;
            return;
        }
        
        SuggestionBanner.Visibility = Visibility.Collapsed;
        _currentSuggestion = null;
    }
    
    private void CloseSuggestionBtn_Click(object sender, RoutedEventArgs e)
    {
        HideSuggestionBanner();
    }
    
    private void IgnoreSuggestionBtn_Click(object sender, RoutedEventArgs e)
    {
        HideSuggestionBanner();
    }
    
    /// <summary>
    /// Ouvre le dialogue de sélection de modèle avec TOUS les modèles disponibles
    /// </summary>
    private void OpenTemplateSelector()
    {
        if (_selectedPatient == null)
            return;
        
        // Récupérer TOUS les noms de modèles depuis le dictionnaire _letterTemplates
        var allTemplateNames = _letterTemplates.Keys.ToList();
        
        // Ouvrir le dialogue
        var dialog = new SelectTemplateDialog(allTemplateNames);
        dialog.Owner = this;
        
        if (dialog.ShowDialog() == true && !string.IsNullOrEmpty(dialog.SelectedTemplate))
        {
            // L'utilisateur a choisi un modèle → Générer le courrier
            var selectedTemplate = dialog.SelectedTemplate;
            GenerateLetterFromTemplate(selectedTemplate);
        }
    }
    
    /// <summary>
    /// Génère un courrier à partir d'un modèle sélectionné
    /// AVEC EXTRACTION INTELLIGENTE des infos depuis les notes
    /// </summary>
    private async void GenerateLetterFromTemplate(string templateName)
    {
        if (_selectedPatient == null || !_letterTemplates.ContainsKey(templateName))
            return;
        
        try
        {
            AddChatMessage("Vous", $"Générer un courrier avec le modèle : {templateName}", Colors.DarkBlue);
            
            StatusTextBlock.Text = $"⏳ Génération avec {templateName}...";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Blue);
            
            // Basculer vers l'onglet Courriers
            AssistantTabControl.SelectedIndex = 1;
            
            var templateMarkdown = _letterTemplates[templateName];
            var patientMetadata = _patientIndex.GetMetadata(_selectedPatient.Id);
            
            // ÉTAPE 1 : Adapter le modèle avec l'IA
            var (success, adaptedMarkdown, error) = await _letterService.AdaptTemplateWithAIAsync(
                _selectedPatient.NomComplet,
                templateName,
                templateMarkdown
            );
            
            if (success && !string.IsNullOrEmpty(adaptedMarkdown))
            {
                LetterEditText.IsReadOnly = false;
                LetterEditText.Background = new SolidColorBrush(Colors.White);
                LetterEditText.Document = MarkdownFlowDocumentConverter.MarkdownToFlowDocument(adaptedMarkdown);
                
                _currentEditingFilePath = null;
                ModifierLetterButton.Visibility = Visibility.Collapsed;
                SupprimerLetterButton.Visibility = Visibility.Collapsed;
                SauvegarderLetterButton.IsEnabled = true;
                
                // ÉTAPE 2 : Détecter les informations manquantes
                var (hasMissing, missingFields, availableInfo) = _letterService.DetectMissingInfo(
                    templateName,
                    adaptedMarkdown,
                    patientMetadata,
                    templateMarkdown
                );
                
                if (hasMissing)
                {
                    // ÉTAPE 3 : 🆕 EXTRACTION IA depuis les notes AVANT d'ouvrir le dialogue
                    StatusTextBlock.Text = "🔍 Extraction des informations depuis les notes...";
                    StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
                    
                    var extractedFromNotes = await _letterService.ExtractMissingInfoFromNotesAsync(
                        _selectedPatient.NomComplet,
                        missingFields
                    );
                    
                    // ÉTAPE 4 : Fusionner les infos (metadata + extraction IA)
                    var allInfo = new Dictionary<string, string>(availableInfo, StringComparer.OrdinalIgnoreCase);
                    foreach (var kvp in extractedFromNotes)
                    {
                        if (!allInfo.ContainsKey(kvp.Key))
                        {
                            allInfo[kvp.Key] = kvp.Value;
                            System.Diagnostics.Debug.WriteLine($"[GenerateLetter] ✓ Info extraite des notes: {kvp.Key} = {kvp.Value}");
                        }
                    }
                    
                    // ÉTAPE 5 : Filtrer les champs VRAIMENT manquants (non trouvés ni dans metadata ni dans notes)
                    var stillMissing = missingFields.Where(f => 
                        !allInfo.ContainsKey(f.FieldName)
                    ).ToList();
                    
                    System.Diagnostics.Debug.WriteLine($"[GenerateLetter] Champs manquants après extraction: {stillMissing.Count}/{missingFields.Count}");
                    
                    // ÉTAPE 6 : Si encore des infos manquantes → Ouvrir dialogue
                    if (stillMissing.Count > 0)
                    {
                        StatusTextBlock.Text = $"❓ {stillMissing.Count} information(s) manquante(s)...";
                        StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
                        
                        var missingDialog = new MissingInfoDialog(stillMissing);
                        missingDialog.Owner = this;
                        
                        if (missingDialog.ShowDialog() == true && missingDialog.CollectedInfo != null)
                        {
                            // Fusionner avec les infos du dialogue
                            foreach (var kvp in missingDialog.CollectedInfo)
                            {
                                allInfo[kvp.Key] = kvp.Value;
                            }
                        }
                    }
                    else
                    {
                        // TOUTES les infos ont été trouvées automatiquement !
                        System.Diagnostics.Debug.WriteLine("[GenerateLetter] ✅ Toutes les infos trouvées automatiquement");
                        StatusTextBlock.Text = "✅ Informations extraites automatiquement";
                        StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
                    }
                    
                    // ÉTAPE 7 : Ré-adapter avec TOUTES les infos
                    if (allInfo.Count > 0)
                    {
                        StatusTextBlock.Text = "⏳ Ré-adaptation avec informations complètes...";
                        StatusTextBlock.Foreground = new SolidColorBrush(Colors.Blue);
                        
                        var (success2, updatedMarkdown, error2) = 
                            await _letterService.AdaptTemplateWithMissingInfoAsync(
                                _selectedPatient.NomComplet,
                                templateName,
                                templateMarkdown,
                                allInfo
                            );
                        
                        if (success2 && !string.IsNullOrEmpty(updatedMarkdown))
                        {
                            LetterEditText.Document = MarkdownFlowDocumentConverter.MarkdownToFlowDocument(updatedMarkdown);
                            AddChatMessage("IA", $"✅ {templateName} généré avec {allInfo.Count} info(s) complétée(s).", Colors.Green);
                            StatusTextBlock.Text = "✅ Document généré et complété";
                            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
                        }
                        else
                        {
                            AddChatMessage("Erreur", $"⚠️ Ré-adaptation échouée: {error2}", Colors.Orange);
                            StatusTextBlock.Text = "⚠️ Erreur ré-adaptation";
                            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
                        }
                    }
                }
                else
                {
                    // Pas d'infos manquantes
                    AddChatMessage("IA", $"✅ {templateName} généré.", Colors.Green);
                    StatusTextBlock.Text = "✅ Document généré";
                    StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
                }
            }
            else
            {
                AddChatMessage("Erreur", $"❌ {error}", Colors.Red);
                StatusTextBlock.Text = $"❌ {error}";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
            }
        }
        catch (Exception ex)
        {
            AddChatMessage("Erreur", $"❌ {ex.Message}", Colors.Red);
            StatusTextBlock.Text = $"❌ {ex.Message}";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
        }
    }
    
    private void ChooseTemplateBtn_Click(object sender, RoutedEventArgs e)
    {
        // Cette méthode n'est plus utilisée avec le nouveau système
        // mais on la garde pour éviter les erreurs de compilation
        OpenTemplateSelector();
    }
    
    private async void TemplateMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem menuItem || _selectedPatient == null)
            return;
        
        var templateName = menuItem.Tag as string;
        if (string.IsNullOrEmpty(templateName) || !_letterTemplates.ContainsKey(templateName))
            return;
        
        // Masquer la suggestion
        HideSuggestionBanner();
        
        // Récupérer et vider la question
        var question = ChatInput.Text.Trim();
        ChatInput.Text = string.Empty;
        
        try
        {
            AddChatMessage("Vous", $"{question} (avec modèle: {templateName})", Colors.DarkBlue);
            
            StatusTextBlock.Text = $"⏳ Génération avec {templateName}...";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Blue);
            
            // Basculer vers Courriers
            AssistantTabControl.SelectedIndex = 1;
            
            var templateMarkdown = _letterTemplates[templateName];
            var patientMetadata = _patientIndex.GetMetadata(_selectedPatient.Id);
            
            var (success, adaptedMarkdown, error) = await _letterService.AdaptTemplateWithAIAsync(
                _selectedPatient.NomComplet,
                templateName,
                templateMarkdown
            );
            
            if (success && !string.IsNullOrEmpty(adaptedMarkdown))
            {
                LetterEditText.IsReadOnly = false;
                LetterEditText.Background = new SolidColorBrush(Colors.White);
                LetterEditText.Document = MarkdownFlowDocumentConverter.MarkdownToFlowDocument(adaptedMarkdown);
                
                _currentEditingFilePath = null;
                ModifierLetterButton.Visibility = Visibility.Collapsed;
                SupprimerLetterButton.Visibility = Visibility.Collapsed;
                SauvegarderLetterButton.IsEnabled = true;
                
                // Gérer infos manquantes
                var (hasMissing, missingFields, availableInfo) = _letterService.DetectMissingInfo(
                    templateName,
                    adaptedMarkdown,
                    patientMetadata
                );
                
                if (hasMissing)
                {
                    var dialog = new MissingInfoDialog(missingFields);
                    dialog.Owner = this;
                    
                    if (dialog.ShowDialog() == true && dialog.CollectedInfo != null)
                    {
                        var allInfo = new Dictionary<string, string>(availableInfo);
                        foreach (var kvp in dialog.CollectedInfo)
                        {
                            allInfo[kvp.Key] = kvp.Value;
                        }
                        
                        var (success2, updatedMarkdown, error2) = 
                            await _letterService.AdaptTemplateWithMissingInfoAsync(
                                _selectedPatient.NomComplet,
                                templateName,
                                templateMarkdown,
                                allInfo
                            );
                        
                        if (success2 && !string.IsNullOrEmpty(updatedMarkdown))
                        {
                            LetterEditText.Document = MarkdownFlowDocumentConverter.MarkdownToFlowDocument(updatedMarkdown);
                        }
                    }
                }
                
                AddChatMessage("IA", $"✅ {templateName} généré.", Colors.Green);
                StatusTextBlock.Text = "✅ Document généré";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
            }
            else
            {
            AddChatMessage("Erreur", $"❌ {error}", Colors.Red);
            }
        }
        catch (Exception ex)
        {
            AddChatMessage("Erreur", $"❌ {ex.Message}", Colors.Red);
        }
    }
    
    // ===== CHARGEMENT PATIENT =====
    
    /// <summary>
    /// Vérifie si le patient a des notes structurées enregistrées
    /// </summary>
    private bool PatientHasStructuredNotes(string nomComplet)
    {
        try
        {
            var patientDir = _storageService.GetPatientDirectory(nomComplet);
            
            if (!Directory.Exists(patientDir))
                return false;
            
            // Vérifier s'il existe des fichiers .md dans le dossier patient
            var mdFiles = Directory.GetFiles(patientDir, "*.md", SearchOption.TopDirectoryOnly);
            return mdFiles.Length > 0;
        }
        catch
        {
            return false;
        }
    }
    
    private void LoadPatientAsync(PatientIndexEntry patient)
    {
        try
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
            
            // Charger notes, courriers, documents, formulaires, ordonnances, synthèse et échanges sauvegardés
            RefreshNotesList();
            RefreshLettersList();
            LoadSavedExchanges();
            RefreshAttestationsList();
            LoadPatientDocuments();
            LoadPatientFormulaires();
            LoadPatientOrdonnances();
            LoadPatientSynthesis();
            
            // Vérifier si le patient a des notes structurées
            bool hasNotes = PatientHasStructuredNotes(patient.NomComplet);
            
            // Désactiver les contrôles de courrier si pas de notes
            TemplateLetterCombo.IsEnabled = hasNotes;
            AutoAdaptAIToggle.IsEnabled = hasNotes;
            
            if (!hasNotes)
            {
                // Reset sélection ComboBox
                TemplateLetterCombo.SelectedIndex = 0;
                
                // Message explicatif
                StatusTextBlock.Text = "⚠️ Patient sans notes - Fonctionnalité courriers désactivée. Structurez d'abord une note.";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
            }
            else
            {
                StatusTextBlock.Text = $"✓ Dossier chargé: {patient.NomComplet}";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
            }
            
            // Clear search et fermer popup
            SearchBox.Text = "";
            SearchPlaceholder.Visibility = Visibility.Visible;
            ValidateBtn.IsEnabled = false;
            SuggestPopup.IsOpen = false;
            
            // Placer le focus sur la zone de note brute pour commencer à travailler
            RawNoteText.Focus();
        }
        catch (Exception ex)
        {
            StatusTextBlock.Text = $"❌ Erreur chargement patient: {ex.Message}";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
            
            MessageBox.Show(
                $"Erreur lors du chargement du dossier patient :\n\n{ex.Message}\n\nStack Trace:\n{ex.StackTrace}",
                "Erreur critique",
                MessageBoxButton.OK,
                MessageBoxImage.Error
            );
        }
    }

    // ===== MÉMOIRE CHAT =====
    
    /// <summary>
    /// Met à jour l'indicateur de mémoire contextuelle
    /// </summary>
    private void UpdateMemoryIndicator()
    {
        // Pour l'instant, cette méthode est un placeholder
        // L'UI n'est pas encore ajoutée dans le XAML
        // TODO: Ajouter TextBlock MemoryIndicator dans MainWindow.xaml
    }
    
    /// <summary>
    /// Sauvegarde un échange de chat avec étiquette
    /// </summary>
    private void SaveExchangeButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedPatient == null || sender is not Button button || button.Tag is not int exchangeIndex)
            return;
        
        if (exchangeIndex < 0 || exchangeIndex >= _chatHistory.Count)
        {
            MessageBox.Show("Échange introuvable dans l'historique.", "Erreur", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        
        var exchange = _chatHistory[exchangeIndex];
        
        // Ouvrir le dialog pour saisir l'étiquette
        var dialog = new SaveChatDialog();
        dialog.Owner = this;
        
        if (dialog.ShowDialog() == true && !string.IsNullOrEmpty(dialog.Etiquette))
        {
            exchange.Etiquette = dialog.Etiquette;
            
            // Sauvegarder l'échange
            var (success, message, filePath) = _storageService.SaveChatExchange(_selectedPatient.NomComplet, exchange);
            
            if (success)
            {
                // Ajouter à la liste des échanges sauvegardés
                _savedChatExchanges.Add(exchange);
                RefreshSavedExchangesList();
                
                // Désactiver le bouton de sauvegarde (déjà sauvegardé)
                button.IsEnabled = false;
                button.Background = new SolidColorBrush(Colors.Gray);
                button.ToolTip = "Échange déjà sauvegardé";
                
                StatusTextBlock.Text = message;
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
            }
            else
            {
                MessageBox.Show(message, "Erreur de sauvegarde", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
    
    /// <summary>
    /// Consulte un échange sauvegardé
    /// </summary>
    private void ViewSavedExchangeBtn_Click(object sender, RoutedEventArgs e)
    {
        if (SavedExchangesList.SelectedItem is not ChatExchange exchange)
        {
            MessageBox.Show("Veuillez sélectionner un échange.", "Information", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        
        // Afficher l'échange dans le chat
        AddChatMessage("📖 Vous (archivé)", exchange.Question, Colors.DarkBlue);
        AddChatMessage("📖 IA (archivé)", exchange.Response, Colors.DarkGreen);
        
        StatusTextBlock.Text = $"✓ Échange du {exchange.Timestamp:dd/MM/yyyy HH:mm} affiché";
        StatusTextBlock.Foreground = new SolidColorBrush(Colors.Blue);
    }
    
    /// <summary>
    /// Supprime un échange sauvegardé
    /// </summary>
    private void DeleteSavedExchangeBtn_Click(object sender, RoutedEventArgs e)
    {
        if (SavedExchangesList.SelectedItem is not ChatExchange exchange || _selectedPatient == null)
        {
            MessageBox.Show("Veuillez sélectionner un échange.", "Information", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        
        var result = MessageBox.Show(
            $"Supprimer cet échange ?\n\nÉtiquette : {exchange.Etiquette}\nDate : {exchange.Timestamp:dd/MM/yyyy HH:mm}",
            "Confirmer",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning
        );
        
        if (result == MessageBoxResult.Yes)
        {
            var (success, message) = _storageService.DeleteChatExchange(_selectedPatient.NomComplet, exchange.Id);
            
            if (success)
            {
                _savedChatExchanges.Remove(exchange);
                RefreshSavedExchangesList();
                
                StatusTextBlock.Text = message;
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
            }
            else
            {
                MessageBox.Show(message, "Erreur", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
    
    /// <summary>
    /// Rafraîchit la liste des échanges sauvegardés
    /// </summary>
    private void RefreshSavedExchangesList()
    {
        SavedExchangesList.ItemsSource = null;
        SavedExchangesList.ItemsSource = _savedChatExchanges;
    }
    
    /// <summary>
    /// Charge les échanges sauvegardés au chargement du patient
    /// </summary>
    private void LoadSavedExchanges()
    {
        if (_selectedPatient == null)
        {
            _savedChatExchanges.Clear();
            RefreshSavedExchangesList();
            return;
        }
        
        var exchanges = _storageService.GetChatExchanges(_selectedPatient.NomComplet);
        _savedChatExchanges = exchanges.ToList();
        RefreshSavedExchangesList();
    }
    
    private void ResetPatientUI()
    {
        // Réinitialiser le fichier en cours d'édition
        _currentEditingFilePath = null;
        
        // RESET MÉMOIRE CHAT
        _chatHistory.Clear();
        _savedChatExchanges.Clear();
        
        // Vider les champs de texte
        RawNoteText.Text = string.Empty;
        StructuredNoteText.Document = new FlowDocument();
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
                
                // Nettoyer le YAML avant affichage
                var cleanedContent = CleanYamlFromMarkdown(content);
                
                // Stocker le fichier en cours d'édition
                _currentEditingFilePath = filePath;
                
                // Charger en mode readonly normal (sans mode consultation)
                StructuredNoteText.IsReadOnly = true;
                StructuredNoteText.Background = new SolidColorBrush(Color.FromRgb(250, 250, 250));
                
                try
                {
                    // Convertir Markdown en FlowDocument formaté
                    StructuredNoteText.Document = MarkdownFlowDocumentConverter.MarkdownToFlowDocument(cleanedContent);
                }
                catch (Exception ex)
                {
                    // En cas d'erreur, afficher le texte brut
                    var fallbackDoc = new FlowDocument();
                    fallbackDoc.Blocks.Add(new Paragraph(new Run(cleanedContent)));
                    StructuredNoteText.Document = fallbackDoc;
                    
                    StatusTextBlock.Text = $"⚠️ Erreur formatage: {ex.Message}";
                    StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
                }
                
                // Afficher boutons Modifier et Supprimer
                ModifierNoteButton.Visibility = Visibility.Visible;
                SupprimerNoteButton.Visibility = Visibility.Visible;
                ValiderSauvegarderButton.IsEnabled = false;
                
                StatusTextBlock.Text = "📄 Note chargée";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Blue);
            }
            catch (Exception ex)
            {
                StatusTextBlock.Text = $"❌ Erreur lecture: {ex.Message}";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
            }
        }
    }
    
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
    
    /// <summary>
    /// Active le mode consultation (note agrandie en plein écran)
    /// </summary>
    private void EnterConsultationMode(string content)
    {
        _isConsultationMode = true;
        
        // Trouver le Grid parent pour modifier les RowDefinitions
        var parentGrid = FindParentGrid(StructuredNoteText);
        if (parentGrid != null)
        {
            // Sauvegarder la référence
            _notesGrid = parentGrid;
            
            // Masquer Row 0 (Synthèse), Row 1 (séparateur), Row 2 (Actions), Row 3 (Note brute) et Row 4 (séparateur)
            parentGrid.RowDefinitions[0].Height = new GridLength(0); // Synthèse
            parentGrid.RowDefinitions[1].Height = new GridLength(0); // Séparateur
            parentGrid.RowDefinitions[2].Height = new GridLength(0); // Actions
            parentGrid.RowDefinitions[3].Height = new GridLength(0); // Note brute
            parentGrid.RowDefinitions[4].Height = new GridLength(0); // Séparateur
        }
        
        // Masquer le label "Note brute" et le label "Note structurée"
        RawNoteLabel.Visibility = Visibility.Collapsed;
        StructuredNoteLabel.Visibility = Visibility.Collapsed;
        
        // Masquer bouton Structurer
        StructurerButton.Visibility = Visibility.Collapsed;
        
        // Afficher bouton Fermer
        FermerConsultationButton.Visibility = Visibility.Visible;
        
        // Charger en mode lecture seule avec contenu formaté (Markdown → FlowDocument)
        StructuredNoteText.IsReadOnly = true;
        StructuredNoteText.Background = new SolidColorBrush(Color.FromRgb(250, 250, 250));
        
        try
        {
            // Convertir Markdown en FlowDocument formaté
            StructuredNoteText.Document = MarkdownFlowDocumentConverter.MarkdownToFlowDocument(content);
        }
        catch (Exception ex)
        {
            // En cas d'erreur, afficher le texte brut
            var fallbackDoc = new FlowDocument();
            fallbackDoc.Blocks.Add(new Paragraph(new Run(content)));
            StructuredNoteText.Document = fallbackDoc;
            
            StatusTextBlock.Text = $"⚠️ Erreur formatage: {ex.Message}";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
        }
        
        // Afficher boutons Modifier et Supprimer
        ModifierNoteButton.Visibility = Visibility.Visible;
        SupprimerNoteButton.Visibility = Visibility.Visible;
        ValiderSauvegarderButton.IsEnabled = false;
    }
    
    /// <summary>
    /// Ferme le mode consultation et revient en mode normal
    /// </summary>
    private void FermerConsultationButton_Click(object sender, RoutedEventArgs e)
    {
        ExitConsultationMode();
    }
    
    /// <summary>
    /// Désactive le mode consultation (retour à l'affichage normal)
    /// </summary>
    private void ExitConsultationMode()
    {
        _isConsultationMode = false;
        
        // Restaurer les RowDefinitions
        if (_notesGrid != null)
        {
            // Row 0: Synthèse (Auto)
            _notesGrid.RowDefinitions[0].Height = GridLength.Auto;
            
            // Row 1: Séparateur (10px)
            _notesGrid.RowDefinitions[1].Height = new GridLength(10);
            
            // Row 2: Actions (Auto)
            _notesGrid.RowDefinitions[2].Height = GridLength.Auto;
            
            // Row 3: Note brute (MinHeight=80, MaxHeight=120)
            _notesGrid.RowDefinitions[3].Height = new GridLength(1, GridUnitType.Star);
            _notesGrid.RowDefinitions[3].MinHeight = 80;
            _notesGrid.RowDefinitions[3].MaxHeight = 120;
            
            // Row 4: Séparateur (3px)
            _notesGrid.RowDefinitions[4].Height = new GridLength(3);
            
            // Row 5: Note structurée (*)
            _notesGrid.RowDefinitions[5].Height = new GridLength(1, GridUnitType.Star);
        }
        
        // Réafficher les labels
        RawNoteLabel.Visibility = Visibility.Visible;
        StructuredNoteLabel.Visibility = Visibility.Visible;
        
        // Réafficher bouton Structurer
        StructurerButton.Visibility = Visibility.Visible;
        
        // Masquer bouton Fermer
        FermerConsultationButton.Visibility = Visibility.Collapsed;
        
        // Vider les zones
        RawNoteText.Text = string.Empty;
        StructuredNoteText.Document = new FlowDocument(); // RichTextBox utilise Document
        
        // Masquer boutons Modifier/Supprimer
        ModifierNoteButton.Visibility = Visibility.Collapsed;
        SupprimerNoteButton.Visibility = Visibility.Collapsed;
        ValiderSauvegarderButton.IsEnabled = false;
        
        // Réinitialiser fichier en cours
        _currentEditingFilePath = null;
        
        // Désélectionner la note dans la liste
        NotesList.SelectedItem = null;
        
        StatusTextBlock.Text = "✓ Mode normal rétabli";
        StatusTextBlock.Foreground = new SolidColorBrush(Colors.Gray);
    }
    
    /// <summary>
    /// Trouve le Grid parent d'un contrôle
    /// </summary>
    private Grid? FindParentGrid(DependencyObject child)
    {
        var parent = System.Windows.Media.VisualTreeHelper.GetParent(child);
        
        while (parent != null)
        {
            if (parent is Grid grid && grid.RowDefinitions.Count == 6)
            {
                return grid;
            }
            parent = System.Windows.Media.VisualTreeHelper.GetParent(parent);
        }
        
        return null;
    }

    private void LoadPatientsInPanel()
    {
        try
        {
            var allPatients = _patientIndex.GetAllPatients();
            var patientDisplayList = new List<PatientDisplayInfo>();
            
            foreach (var patient in allPatients)
            {
                var metadata = _patientIndex.GetMetadata(patient.Id);
                var lastConsult = _patientIndex.GetLastConsultationDate(patient.Id);
                var creationDate = _patientIndex.GetCreationDate(patient.Id);
                
                patientDisplayList.Add(new PatientDisplayInfo
                {
                    Patient = patient,
                    AgeDisplay = metadata?.Age.HasValue == true ? $"{metadata.Age} ans" : "-",
                    LastConsultDisplay = lastConsult.HasValue ? lastConsult.Value.ToString("dd/MM/yyyy") : "Jamais",
                    CreationDisplay = creationDate.ToString("dd/MM/yyyy"),
                    LastConsultDate = lastConsult,
                    CreationDate = creationDate
                });
            }
            
            // Appliquer tri par défaut (Nom A→Z)
            ApplyPatientSorting("NomAsc", patientDisplayList);
            
            // Mettre à jour compteur
            UpdatePatientCount(patientDisplayList.Count);
        }
        catch (Exception ex)
        {
            StatusTextBlock.Text = $"❌ Erreur chargement patients: {ex.Message}";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
        }
    }
    
    // ===== TOGGLE LISTE PATIENTS =====
    
    private void TogglePatientsBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_isPatientsListVisible)
        {
            // MASQUER la liste
            PatientsPanelColumn.Width = new GridLength(0);
            TogglePatientsBtn.Content = "▶";
            _isPatientsListVisible = false;
            
            StatusTextBlock.Text = "📋 Liste patients masquée";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Gray);
        }
        else
        {
            // AFFICHER la liste
            PatientsPanelColumn.Width = new GridLength(220);
            TogglePatientsBtn.Content = "◀";
            _isPatientsListVisible = true;
            
            // Charger les patients si ce n'est pas déjà fait
            if (PatientsDataGrid.ItemsSource == null)
            {
                LoadPatientsInPanel();
            }
            
            StatusTextBlock.Text = "📋 Liste patients affichée";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Gray);
        }
    }
    
    private void ApplyPatientSorting(string sortMode, List<PatientDisplayInfo> patients)
    {
        IEnumerable<PatientDisplayInfo> sorted = patients;
        
        switch (sortMode)
        {
            case "NomAsc":
                sorted = patients.OrderBy(p => p.Patient.Nom).ThenBy(p => p.Patient.Prenom);
                break;
            case "NomDesc":
                sorted = patients.OrderByDescending(p => p.Patient.Nom).ThenByDescending(p => p.Patient.Prenom);
                break;
            case "ConsultDesc":
                sorted = patients.OrderByDescending(p => p.LastConsultDate ?? DateTime.MinValue);
                break;
            case "ConsultAsc":
                sorted = patients.OrderBy(p => p.LastConsultDate ?? DateTime.MaxValue);
                break;
        }
        
        PatientsDataGrid.ItemsSource = sorted.ToList();
    }
    
    private void UpdatePatientCount(int count)
    {
        PatientCountTextBlock.Text = count == 0 ? "Aucun patient" :
                                     count == 1 ? "1 patient" :
                                     $"{count} patients";
    }
    
    private void PatientsDataGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        bool hasSelection = PatientsDataGrid.SelectedItem != null;
        DeletePatientButton.IsEnabled = hasSelection;
    }
    
    private void PatientsDataGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (PatientsDataGrid.SelectedItem is PatientDisplayInfo displayInfo)
        {
            LoadPatientAsync(displayInfo.Patient);
        }
    }
    
    private async void DeletePatientButton_Click(object sender, RoutedEventArgs e)
    {
        if (PatientsDataGrid.SelectedItem is not PatientDisplayInfo displayInfo)
        {
            MessageBox.Show("Veuillez sélectionner un patient.", "Information",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        
        var patient = displayInfo.Patient;
        
        // Compter le contenu du dossier
        var (noteCount, courrierCount, attestationCount, chatCount) = CountPatientContent(patient.Id);
        
        var message = $"⚠️ Supprimer définitivement le dossier de {patient.NomComplet} ?\n\n" +
                     $"Contenu du dossier :\n" +
                     $"• {noteCount} note(s) clinique(s)\n" +
                     $"• {courrierCount} courrier(s)\n" +
                     $"• {attestationCount} attestation(s)\n" +
                     $"• {chatCount} échange(s) sauvegardé(s)\n\n" +
                     $"⚠️ Cette action est IRRÉVERSIBLE !\n\n" +
                     $"Êtes-vous sûr ?";
        
        var result = MessageBox.Show(message, "Confirmer la suppression",
            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        
        if (result == MessageBoxResult.Yes)
        {
            var (success, deleteMessage) = _patientIndex.DeletePatient(patient.Id);
            
            if (success)
            {
                MessageBox.Show($"✅ {deleteMessage}", "Suppression réussie",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                
                // Recharger la liste
                LoadPatientsInPanel();
                
                StatusTextBlock.Text = "✅ Patient supprimé";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
            }
            else
            {
                MessageBox.Show($"❌ {deleteMessage}", "Erreur",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
    
    private (int notes, int courriers, int attestations, int chats) CountPatientContent(string patientId)
    {
        try
        {
            var patient = _patientIndex.GetAllPatients().FirstOrDefault(p => p.Id == patientId);
            if (patient == null)
                return (0, 0, 0, 0);
            
            int noteCount = 0;
            int courrierCount = 0;
            int attestationCount = 0;
            int chatCount = 0;
            
            // Compter notes
            foreach (var yearDir in Directory.GetDirectories(patient.DirectoryPath)
                .Where(d => int.TryParse(Path.GetFileName(d), out _)))
            {
                noteCount += Directory.GetFiles(yearDir, "*.md", SearchOption.AllDirectories).Length;
            }
            
            // Compter courriers
            var courriersDir = Path.Combine(patient.DirectoryPath, "courriers");
            if (Directory.Exists(courriersDir))
            {
                courrierCount = Directory.GetFiles(courriersDir, "*.md", SearchOption.TopDirectoryOnly).Length;
            }
            
            // Compter attestations
            var attestationsDir = Path.Combine(patient.DirectoryPath, "attestations");
            if (Directory.Exists(attestationsDir))
            {
                attestationCount = Directory.GetFiles(attestationsDir, "*.md", SearchOption.TopDirectoryOnly).Length;
            }
            
            // Compter chats
            var chatDir = Path.Combine(patient.DirectoryPath, "chat");
            if (Directory.Exists(chatDir))
            {
                chatCount = Directory.GetFiles(chatDir, "*.json", SearchOption.TopDirectoryOnly).Length;
            }
            
            return (noteCount, courrierCount, attestationCount, chatCount);
        }
        catch
        {
            return (0, 0, 0, 0);
        }
    }
    
    private void AnalysePromptsBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            StatusTextBlock.Text = "⏳ Ouverture...";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Blue);
            
            var dialog = new PromptsAnalysisDialog();
            dialog.Owner = this;
            dialog.ShowDialog();
            
            StatusTextBlock.Text = "✓ Analyse des prompts fermée";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Blue);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Erreur lors de l'ouverture du dialogue :\n\n{ex.Message}\n\nStack Trace:\n{ex.StackTrace}", 
                "Erreur d'initialisation", 
                MessageBoxButton.OK, 
                MessageBoxImage.Error
            );
            
            StatusTextBlock.Text = $"❌ Erreur: {ex.Message}";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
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

        // Désactiver boutons pendant génération
        StructurerButton.IsEnabled = false;
        ValiderSauvegarderButton.IsEnabled = false;
        ValiderSauvegarderButton.Background = new SolidColorBrush(Color.FromRgb(189, 195, 199)); // Gris
        
        StatusTextBlock.Text = "⏳ Structuration en cours...";
        StatusTextBlock.Foreground = new SolidColorBrush(Colors.Blue);
        StructuredNoteText.Document = new FlowDocument();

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
                
                // Nouvelle note structurée → Mode édition direct avec formatage
                StructuredNoteText.IsReadOnly = false;
                StructuredNoteText.Background = new SolidColorBrush(Colors.White);
                
                try
                {
                    // Convertir Markdown en FlowDocument formaté
                    StructuredNoteText.Document = MarkdownFlowDocumentConverter.MarkdownToFlowDocument(result);
                }
                catch
                {
                    // Si erreur, utiliser texte brut
                    var doc = new FlowDocument();
                    doc.Blocks.Add(new Paragraph(new Run(result)));
                    StructuredNoteText.Document = doc;
                }
                
                // Masquer bouton Modifier, réactiver bouton Sauvegarder en VERT
                ModifierNoteButton.Visibility = Visibility.Collapsed;
                ValiderSauvegarderButton.IsEnabled = true;
                ValiderSauvegarderButton.Background = new SolidColorBrush(Color.FromRgb(39, 174, 96)); // Vert
                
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

        // Vérifier que le document n'est pas vide
        if (StructuredNoteText.Document == null || StructuredNoteText.Document.Blocks.Count == 0)
        {
            StatusTextBlock.Text = "⚠️ Aucune note structurée à sauvegarder.";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
            return;
        }

        try
        {
            // Convertir FlowDocument → Markdown pour sauvegarde
            var markdownContent = MarkdownFlowDocumentConverter.FlowDocumentToMarkdown(StructuredNoteText.Document);
            
            bool success;
            string message;
            
            // Si on édite un fichier existant → Écraser
            if (_currentEditingFilePath != null)
            {
                (success, message) = _storageService.UpdateStructuredNote(
                    _currentEditingFilePath,
                    markdownContent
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
                        markdownContent
                    );
                    _isCurrentContentLetter = false; // Réinitialiser le flag
                }
                else
                {
                    // Note normale → Utiliser StorageService
                    (success, message, filePath) = _storageService.SaveStructuredNote(
                        _selectedPatient.NomComplet,
                        markdownContent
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
                
                // RESET AUTOMATIQUE après sauvegarde réussie
                // Vider les zones de texte
                RawNoteText.Text = string.Empty;
                StructuredNoteText.Document = new FlowDocument();
                
                // Remettre zone structurée en readonly
                StructuredNoteText.IsReadOnly = true;
                StructuredNoteText.Background = new SolidColorBrush(Color.FromRgb(250, 250, 250));
                
                // Masquer tous les boutons d'édition
                ModifierNoteButton.Visibility = Visibility.Collapsed;
                SupprimerNoteButton.Visibility = Visibility.Collapsed;
                ValiderSauvegarderButton.IsEnabled = false;
                
                // Réinitialiser le fichier en cours
                _currentEditingFilePath = null;
                
                // Désélectionner l'élément dans la liste
                NotesList.SelectedItem = null;
                
                StatusTextBlock.Text = message + " ✓ Prêt pour une nouvelle note";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
                
                // Recharger liste notes
                RefreshNotesList();
                
                // Placer le focus sur la zone de note brute pour continuer à travailler
                RawNoteText.Focus();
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
            
            // ANCIEN SYSTÈME DÉSACTIVÉ - Utiliser le banner de suggestion à la place
            // Le nouveau système détecte automatiquement l'intent pendant la frappe
            // et affiche un banner avec bouton "Générer" pour confirmation
            if (false && _letterService.IsLetterIntent(question))
            {
                StatusTextBlock.Text = "⏳ Génération du courrier...";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Blue);
                
                var (success, markdown, error) = await _letterService.GenerateLetterAsync(_selectedPatient.NomComplet, question);
                
                if (success)
                {
                    // Basculer vers l'onglet Courriers
                    AssistantTabControl.SelectedIndex = 1;
                    
                    // Afficher le brouillon dans la zone courrier dédiée (éditable) avec conversion Markdown → FlowDocument
                    LetterEditText.IsReadOnly = false;
                    LetterEditText.Background = new SolidColorBrush(Colors.White);
                    LetterEditText.Document = MarkdownFlowDocumentConverter.MarkdownToFlowDocument(markdown);
                    
                    // Réinitialiser _currentEditingFilePath (nouveau brouillon)
                    _currentEditingFilePath = null;
                    
                    // Activer bouton sauvegarder courrier
                    ModifierLetterButton.Visibility = Visibility.Collapsed;
                    SupprimerLetterButton.Visibility = Visibility.Collapsed;
                    SauvegarderLetterButton.IsEnabled = true;
                    
                    // DÉTECTER LES PLACEHOLDERS MANQUANTS (comme pour les templates)
                    var patientMetadata = _patientIndex.GetMetadata(_selectedPatient.Id);
                    var (hasMissing, missingFields, availableInfo) = _letterService.DetectMissingInfo(
                        "Courrier via chat",  // Nom générique
                        markdown,
                        patientMetadata
                    );
                    
                    // Si des placeholders REQUIS sont détectés → Ouvrir dialogue
                    if (hasMissing && missingFields.Any(f => f.IsRequired))
                    {
                        StatusTextBlock.Text = "❓ Informations requises manquantes...";
                        StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
                        
                        var dialog = new MissingInfoDialog(missingFields);
                        dialog.Owner = this;
                        
                        if (dialog.ShowDialog() == true && dialog.CollectedInfo != null)
                        {
                            // FUSIONNER infos disponibles (École/Classe depuis metadata) + infos collectées
                            var allInfo = new Dictionary<string, string>(availableInfo);
                            foreach (var kvp in dialog.CollectedInfo)
                            {
                                allInfo[kvp.Key] = kvp.Value;
                            }
                            
                            // RÉ-ADAPTER LE COURRIER avec l'IA (au lieu de regex)
                            StatusTextBlock.Text = "⏳ Ré-adaptation avec infos complètes...";
                            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Blue);
                            
                            var (success2, updatedMarkdown, error2) = 
                                await _letterService.AdaptTemplateWithMissingInfoAsync(
                                    _selectedPatient.NomComplet,
                                    "Courrier via chat",
                                    markdown,  // Markdown original
                                    allInfo    // Toutes les infos fusionnées
                                );
                            
                            if (success2 && !string.IsNullOrEmpty(updatedMarkdown))
                            {
                                // Mettre à jour l'affichage avec le markdown ré-adapté par l'IA
                                LetterEditText.Document = MarkdownFlowDocumentConverter.MarkdownToFlowDocument(updatedMarkdown);
                                
                                AddChatMessage("IA", "✅ Courrier ré-adapté avec vos informations. Vous pouvez le modifier puis sauvegarder.", Colors.Green);
                                StatusTextBlock.Text = "✅ Courrier complété - Vous pouvez sauvegarder";
                                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
                            }
                            else
                            {
                                // Ré-adaptation échouée → Garder version originale
                                AddChatMessage("IA", $"⚠️ Erreur ré-adaptation: {error2}. Brouillon original conservé.", Colors.Orange);
                                StatusTextBlock.Text = $"⚠️ Erreur ré-adaptation: {error2}";
                                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
                            }
                        }
                        else
                        {
                            // Utilisateur a annulé → Garder version avec placeholders
                            AddChatMessage("IA", "⚠️ Brouillon avec placeholders. Complétez-les manuellement puis sauvegardez.", Colors.Orange);
                            StatusTextBlock.Text = "⚠️ Complétez les placeholders manuellement";
                            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
                        }
                    }
                    else
                    {
                        // Pas de placeholders manquants
                        AddChatMessage("IA", "📄 Brouillon de courrier généré dans l'onglet Courriers. Vous pouvez le modifier puis sauvegarder.", Colors.Purple);
                        StatusTextBlock.Text = "✓ Brouillon généré dans onglet Courriers";
                        StatusTextBlock.Foreground = new SolidColorBrush(Colors.Purple);
                    }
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
                    null  // Ne pas passer le contenu RichTextBox au chat
                );

                string contexte = hasContext ? contextText : string.Empty;

                if (!hasContext)
                {
                    AddChatMessage("Système", "⚠️ Aucune note disponible. L'IA répondra sans contexte patient.", Colors.Gray);
                }

                var (success, result) = await _openAIService.ChatAvecContexteAsync(contexte, question, _chatHistory, null);

                if (success)
                {
                    var reponse = result;
                    if (hasContext)
                    {
                        reponse += $"\n\n━━━━━━━━━━━━━━━━━━━━━━━━━\n📎 Contexte : {contextInfo}";
                    }
                    
                    // Ajouter à l'historique temporaire AVANT d'afficher (pour que le bouton apparaisse)
                    _chatHistory.Add(new ChatExchange
                    {
                        Question = question,
                        Response = result,
                        Timestamp = DateTime.Now
                    });
                    
                    // Limiter à 3 échanges (FIFO)
                    if (_chatHistory.Count > 3)
                    {
                        _chatHistory.RemoveAt(0);
                    }
                    
                    // PUIS afficher le message avec le bouton 💾
                    AddChatMessage("IA", reponse, Colors.DarkGreen);
                    
                    // Mettre à jour l'indicateur de mémoire
                    UpdateMemoryIndicator();
                    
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
    
    private void RefreshLettersList()
    {
        if (_selectedPatient == null)
        {
            LettersList.ItemsSource = null;
            return;
        }
        
        // Récupérer tous les courriers (brouillons + validés)
        var (drafts, validated) = _letterService.GetLetters(_selectedPatient.NomComplet);
        var allLetters = drafts.Concat(validated).OrderByDescending(l => l.Date).ToList();
        
        var letterItems = allLetters.Select(l => new {
            DateLabel = l.Date.ToString("dd/MM/yyyy HH:mm"),
            Preview = l.Title,
            FilePath = l.FilePath
        }).ToList();
        
        LettersList.ItemsSource = letterItems;
    }
    
    private void LettersList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LettersList.SelectedItem != null)
        {
            var item = LettersList.SelectedItem;
            var filePathProp = item.GetType().GetProperty("FilePath");
            var filePath = (string)filePathProp!.GetValue(item)!;
            
            try
            {
                var markdown = File.ReadAllText(filePath);
                
                // Stocker le fichier en cours d'édition
                _currentEditingFilePath = filePath;
                
                // Charger en mode lecture seule avec conversion Markdown → FlowDocument
                LetterEditText.IsReadOnly = true;
                LetterEditText.Background = new SolidColorBrush(Color.FromRgb(250, 250, 250));
                LetterEditText.Document = MarkdownFlowDocumentConverter.MarkdownToFlowDocument(markdown);
                
                // Afficher boutons Modifier, Supprimer et Imprimer
                ModifierLetterButton.Visibility = Visibility.Visible;
                SupprimerLetterButton.Visibility = Visibility.Visible;
                SauvegarderLetterButton.IsEnabled = false;
                ImprimerLetterButton.Visibility = Visibility.Visible;
                
                StatusTextBlock.Text = "📄 Courrier chargé (lecture seule)";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Blue);
            }
            catch (Exception ex)
            {
                StatusTextBlock.Text = $"❌ Erreur lecture: {ex.Message}";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
            }
        }
    }
    
    private void LettersList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (LettersList.SelectedItem != null)
        {
            var item = LettersList.SelectedItem;
            var filePathProp = item.GetType().GetProperty("FilePath");
            var filePath = (string)filePathProp!.GetValue(item)!;
            
            try
            {
                // Chercher le fichier .docx correspondant
                var docxPath = Path.ChangeExtension(filePath, ".docx");
                
                if (File.Exists(docxPath))
                {
                    // Ouvrir le fichier .docx avec le programme par défaut
                    var psi = new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = docxPath,
                        UseShellExecute = true
                    };
                    System.Diagnostics.Process.Start(psi);
                    
                    StatusTextBlock.Text = "📄 Courrier ouvert dans LibreOffice";
                    StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
                }
                else
                {
                    StatusTextBlock.Text = "⚠️ Fichier .docx introuvable. Sauvegardez d'abord le courrier.";
                    StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
                }
            }
            catch (Exception ex)
            {
                StatusTextBlock.Text = $"❌ Erreur ouverture: {ex.Message}";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
            }
        }
    }
    
    private void ImprimerLetterButton_Click(object sender, RoutedEventArgs e)
    {
        if (_currentEditingFilePath == null)
        {
            StatusTextBlock.Text = "⚠️ Aucun courrier sélectionné";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
            return;
        }
        
        try
        {
            // Chercher le fichier .docx correspondant
            var docxPath = Path.ChangeExtension(_currentEditingFilePath, ".docx");
            
            if (!File.Exists(docxPath))
            {
                StatusTextBlock.Text = "⚠️ Fichier .docx introuvable. Sauvegardez d'abord le courrier.";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
                return;
            }
            
            // Imprimer directement avec le verbe "print" de Windows
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = docxPath,
                Verb = "print",
                UseShellExecute = true,
                CreateNoWindow = true
            };
            
            System.Diagnostics.Process.Start(psi);
            
            StatusTextBlock.Text = "🖨️ Document envoyé à l'imprimante par défaut";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
        }
        catch (Exception ex)
        {
            StatusTextBlock.Text = $"❌ Erreur impression: {ex.Message}";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
        }
    }
    
    // ===== HANDLERS COURRIERS DÉDIÉS =====
    
    private void LetterEditText_TextChanged(object sender, TextChangedEventArgs e)
    {
        // Activer sauvegarde si texte modifié en mode édition (RichTextBox vérifie si le document a du contenu)
        if (!LetterEditText.IsReadOnly && LetterEditText.Document != null && LetterEditText.Document.Blocks.Count > 0)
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
                // Supprimer le fichier .md
                File.Delete(_currentEditingFilePath);
                
                // Supprimer aussi le fichier .docx correspondant
                var docxPath = Path.ChangeExtension(_currentEditingFilePath, ".docx");
                if (File.Exists(docxPath))
                {
                    File.Delete(docxPath);
                }
                
                // Réinitialiser interface courrier (RichTextBox avec nouveau document vide)
                _currentEditingFilePath = null;
                LetterEditText.Document = new FlowDocument();
                LetterEditText.IsReadOnly = true;
                LetterEditText.Background = new SolidColorBrush(Color.FromRgb(250, 250, 250));
                
                ModifierLetterButton.Visibility = Visibility.Collapsed;
                SupprimerLetterButton.Visibility = Visibility.Collapsed;
                SauvegarderLetterButton.IsEnabled = false;
                
                StatusTextBlock.Text = "✅ Courrier supprimé (.md + .docx)";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
                
                // Recharger liste courriers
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
        if (_selectedPatient == null || LetterEditText.Document == null || LetterEditText.Document.Blocks.Count == 0)
        {
            StatusTextBlock.Text = "⚠️ Rien à sauvegarder";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
            return;
        }
        
        try
        {
            // Convertir FlowDocument → Markdown
            var markdown = MarkdownFlowDocumentConverter.FlowDocumentToMarkdown(LetterEditText.Document);
            
            bool success;
            string message;
            string? mdFilePath = _currentEditingFilePath;
            
            if (_currentEditingFilePath != null)
            {
                // Mise à jour fichier existant
                File.WriteAllText(_currentEditingFilePath, markdown);
                success = true;
                message = "Courrier mis à jour";
            }
            else
            {
                // Nouveau brouillon → Sauvegarder
                (success, message, mdFilePath) = _letterService.SaveDraft(
                    _selectedPatient.NomComplet,
                    markdown
                );
                
                if (success && mdFilePath != null)
                {
                    _currentEditingFilePath = mdFilePath;
                }
            }
            
            // Exporter en .docx avec styles préservés
            if (success && mdFilePath != null)
            {
                var (exportSuccess, exportMessage, docxPath) = _letterService.ExportToDocx(
                    _selectedPatient.NomComplet,
                    markdown,
                    mdFilePath
                );
                
                if (exportSuccess)
                {
                    message = $"✅ Courrier sauvegardé et exporté (.docx)";
                }
                else
                {
                    message = $"⚠️ Sauvegardé mais erreur export: {exportMessage}";
                }
            }
            
            StatusTextBlock.Text = message;
            StatusTextBlock.Foreground = new SolidColorBrush(success ? Colors.Green : Colors.Orange);
            
            // Retour mode lecture
            LetterEditText.IsReadOnly = true;
            LetterEditText.Background = new SolidColorBrush(Color.FromRgb(250, 250, 250));
            
            ModifierLetterButton.Visibility = Visibility.Visible;
            SupprimerLetterButton.Visibility = Visibility.Visible;
            SauvegarderLetterButton.IsEnabled = false;
            
            // Recharger liste courriers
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
        
        var messageBlock = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Padding = new Thickness(8),
            FontFamily = new FontFamily("Segoe UI Emoji, Segoe UI, Arial") // Meilleur support emojis
        };

        // En-tête (auteur)
        var headerRun = new Run($"{author}\n")
        {
            FontWeight = FontWeights.Bold,
            Foreground = new SolidColorBrush(color),
            FontSize = 11
        };
        messageBlock.Inlines.Add(headerRun);

        // Contenu du message avec parsing Markdown
        ParseMarkdownToInlines(message, messageBlock, Colors.Black);
        
        Grid.SetColumn(messageBlock, 0);
        messageGrid.Children.Add(messageBlock);
        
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
    
    private void LoadCustomTemplates()
    {
        try
        {
            var customTemplates = _templateManager.GetCustomTemplates();
            
            // Ajouter les templates personnalisés au ComboBox des courriers
            foreach (var template in customTemplates)
            {
                var comboItem = new ComboBoxItem { Content = $"[Personnel] {template.Name}" };
                TemplateLetterCombo.Items.Add(comboItem);
                
                // Ajouter aussi au dictionnaire _letterTemplates
                _letterTemplates[$"[Personnel] {template.Name}"] = template.Markdown;
            }
            
            // Rafraîchir la liste dans l'onglet Templates
            RefreshCustomTemplatesList();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[TemplateManager] Erreur chargement: {ex.Message}");
        }
    }
    
    private async void AnalyzeLetterBtn_Click(object sender, RoutedEventArgs e)
    {
        var exampleLetter = ExampleLetterTextBox.Text.Trim();
        
        if (string.IsNullOrEmpty(exampleLetter))
        {
            MessageBox.Show("Veuillez coller un exemple de courrier.", "Information", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        
        try
        {
            AnalyzeLetterBtn.IsEnabled = false;
            StatusTextBlock.Text = "⏳ Analyse IA en cours...";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Blue);
            
            var (success, templateMarkdown, suggestedName, variables, error) = 
                await _templateExtractor.ExtractTemplateFromExample(exampleLetter);
            
            if (success)
            {
                _currentExtractedTemplate = templateMarkdown;
                _currentExtractedVariables = variables;
                
                TemplateNameTextBox.Text = suggestedName;
                TemplateVariablesTextBox.Text = string.Join(", ", variables.Select(v => $"{{{{{v}}}}}"));
                TemplatePreviewTextBox.Text = templateMarkdown;
                
                TemplateResultPanel.Visibility = Visibility.Visible;
                
                StatusTextBlock.Text = "✅ Template extrait avec succès";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
            }
            else
            {
                MessageBox.Show($"Erreur lors de l'extraction :\n\n{error}", "Erreur", MessageBoxButton.OK, MessageBoxImage.Error);
                StatusTextBlock.Text = $"❌ {error}";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Erreur : {ex.Message}", "Erreur", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            AnalyzeLetterBtn.IsEnabled = true;
        }
    }
    
    private void SaveTemplateBtn_Click(object sender, RoutedEventArgs e)
    {
        var templateName = TemplateNameTextBox.Text.Trim();
        
        if (string.IsNullOrEmpty(templateName) || string.IsNullOrEmpty(_currentExtractedTemplate))
        {
            MessageBox.Show("Veuillez analyser un courrier d'abord.", "Information", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        
        var (success, message, templateId) = _templateManager.AddTemplate(
            templateName,
            _currentExtractedTemplate,
            _currentExtractedVariables
        );
        
        if (success)
        {
            // Réinitialiser
            ExampleLetterTextBox.Text = string.Empty;
            TemplateResultPanel.Visibility = Visibility.Collapsed;
            _currentExtractedTemplate = null;
            _currentExtractedVariables.Clear();
            
            // Recharger les templates
            LoadCustomTemplates();
            
            MessageBox.Show($"✅ {message}", "Succès", MessageBoxButton.OK, MessageBoxImage.Information);
            StatusTextBlock.Text = "✅ Template sauvegardé";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
        }
        else
        {
            MessageBox.Show($"❌ {message}", "Erreur", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
    
    private void RefreshCustomTemplatesList()
    {
        CustomTemplatesList.ItemsSource = null;
        CustomTemplatesList.ItemsSource = _templateManager.GetCustomTemplates();
    }
    
    private void PreviewTemplateBtn_Click(object sender, RoutedEventArgs e)
    {
        if (CustomTemplatesList.SelectedItem is not LetterTemplate template)
        {
            MessageBox.Show("Veuillez sélectionner un template.", "Information", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        
        MessageBox.Show(template.Markdown, $"Aperçu : {template.Name}", MessageBoxButton.OK, MessageBoxImage.Information);
    }
    
    private void EditTemplateBtn_Click(object sender, RoutedEventArgs e)
    {
        if (CustomTemplatesList.SelectedItem is not LetterTemplate template)
        {
            MessageBox.Show("Veuillez sélectionner un template.", "Information", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        
        MessageBox.Show("Fonctionnalité d'édition à implémenter.", "Info", MessageBoxButton.OK, MessageBoxImage.Information);
    }
    
    private void DeleteTemplateBtn_Click(object sender, RoutedEventArgs e)
    {
        if (CustomTemplatesList.SelectedItem is not LetterTemplate template)
        {
            MessageBox.Show("Veuillez sélectionner un template.", "Information", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        
        var result = MessageBox.Show(
            $"Supprimer le template '{template.Name}' ?",
            "Confirmer",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning
        );
        
        if (result == MessageBoxResult.Yes)
        {
            var (success, message) = _templateManager.DeleteTemplate(template.Id);
            
            if (success)
            {
                // Recharger les templates
                LoadCustomTemplates();
                MessageBox.Show($"✅ {message}", "Succès", MessageBoxButton.OK, MessageBoxImage.Information);
                StatusTextBlock.Text = "✅ Template supprimé";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
            }
            else
            {
                MessageBox.Show($"❌ {message}", "Erreur", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
    
    // ===== ATTESTATIONS =====
    
    private async void GenerateCustomAttestationButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedPatient == null)
        {
            MessageBox.Show("Veuillez d'abord sélectionner un patient.", "Information",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        
        try
        {
            // Ouvrir le dialog de saisie de consigne
            var dialog = new CustomAttestationDialog();
            dialog.Owner = this;
            
            if (dialog.ShowDialog() != true || string.IsNullOrEmpty(dialog.Consigne))
            {
                return;
            }
            
            var consigne = dialog.Consigne;
            
            StatusTextBlock.Text = "⏳ Génération IA en cours...";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Blue);
            
            // Récupérer métadonnées patient
            var metadata = _patientIndex.GetMetadata(_selectedPatient.Id);
            
            // Générer avec l'IA
            var (success, markdown, error) = await _attestationService.GenerateCustomAttestationAsync(
                consigne,
                metadata
            );
            
            if (success && !string.IsNullOrEmpty(markdown))
            {
                // Remplacer les placeholders avec les vraies valeurs
                var allFields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                allFields["Medecin"] = _settings.Medecin;
                allFields["Date_Jour"] = DateTime.Now.ToString("dd/MM/yyyy");
                
                if (metadata != null)
                {
                    if (!string.IsNullOrEmpty(metadata.Nom) && !string.IsNullOrEmpty(metadata.Prenom))
                        allFields["Nom_Prenom"] = $"{metadata.Nom.ToUpper()} {metadata.Prenom}";
                    
                    if (!string.IsNullOrEmpty(metadata.DobFormatted))
                        allFields["Date_Naissance"] = metadata.DobFormatted;
                }
                
                // Remplacer les placeholders
                foreach (var kvp in allFields)
                {
                    var placeholder = $"{{{{{kvp.Key}}}}}";
                    markdown = markdown.Replace(placeholder, kvp.Value);
                }
                
                // Afficher preview
                try
                {
                    var doc = MarkdownFlowDocumentConverter.MarkdownToFlowDocument(markdown);
                    AttestationPreviewText.Document = doc;
                }
                catch
                {
                    AttestationPreviewText.Document = new FlowDocument();
                }
                
                // Sauvegarder et exporter
                var (saveSuccess, saveMessage, mdPath, docxPath) = 
                    _attestationService.SaveAndExportAttestation(
                        _selectedPatient.NomComplet,
                        "Personnalisée",
                        markdown
                    );
                
                if (saveSuccess)
                {
                    StatusTextBlock.Text = "✅ " + saveMessage;
                    StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
                    
                    // Recharger la liste
                    RefreshAttestationsList();
                    
                    // Afficher boutons action
                    ModifierAttestationButton.Visibility = Visibility.Visible;
                    ModifierAttestationButton.Tag = mdPath;
                    SupprimerAttestationButton.Visibility = Visibility.Visible;
                    SupprimerAttestationButton.Tag = mdPath;
                    ImprimerAttestationButton.Visibility = Visibility.Visible;
                    ImprimerAttestationButton.Tag = docxPath;
                }
                else
                {
                    MessageBox.Show(saveMessage, "Erreur", MessageBoxButton.OK, MessageBoxImage.Error);
                    StatusTextBlock.Text = "❌ Erreur sauvegarde";
                    StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
                }
            }
            else
            {
                MessageBox.Show($"Erreur génération :\n\n{error}", "Erreur",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                StatusTextBlock.Text = "❌ " + error;
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Erreur : {ex.Message}", "Erreur",
                MessageBoxButton.OK, MessageBoxImage.Error);
            StatusTextBlock.Text = $"❌ {ex.Message}";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
        }
    }
    
    private void AttestationTypeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (AttestationTypeCombo.SelectedIndex <= 0 || _selectedPatient == null)
        {
            GenererAttestationButton.IsEnabled = false;
            AttestationPreviewText.Document = new FlowDocument();
            return;
        }
        
        var selectedItem = AttestationTypeCombo.SelectedItem as ComboBoxItem;
        if (selectedItem?.Tag is string attestationType)
        {
            GenererAttestationButton.IsEnabled = true;
            
            // Afficher aperçu du modèle
            var template = _attestationService.GetTemplate(attestationType);
            if (template != null)
            {
                try
                {
                    var previewDoc = MarkdownFlowDocumentConverter.MarkdownToFlowDocument(template.Markdown);
                    AttestationPreviewText.Document = previewDoc;
                }
                catch
                {
                    AttestationPreviewText.Document = new FlowDocument();
                }
            }
        }
    }
    
    private void GenererAttestationButton_Click(object sender, RoutedEventArgs e)
    {
        // Détecter si on est en mode sauvegarde (bouton = "💾 Sauvegarder")
        if (GenererAttestationButton.Content.ToString() == "💾 Sauvegarder")
        {
            SauvegarderAttestationModifiee();
            return;
        }
        
        // Mode génération normal
        if (_selectedPatient == null || AttestationTypeCombo.SelectedIndex <= 0)
        {
            MessageBox.Show("Veuillez sélectionner un patient et un type d'attestation.", "Information", 
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        
        var selectedItem = AttestationTypeCombo.SelectedItem as ComboBoxItem;
        if (selectedItem?.Tag is not string attestationType)
            return;
        
        try
        {
            var metadata = _patientIndex.GetMetadata(_selectedPatient.Id);
            var (missingRequired, missingOptional) = _attestationService.DetectMissingFields(attestationType, metadata);
            
            // Ouvrir dialogue si infos manquantes
            Dictionary<string, string> userFields = new();
            if (missingRequired.Count > 0 || missingOptional.Count > 0)
            {
                var dialog = new AttestationInfoDialog(missingRequired, missingOptional);
                dialog.Owner = this;
                
                if (dialog.ShowDialog() != true || dialog.CollectedInfo == null)
                {
                    StatusTextBlock.Text = "❌ Génération annulée";
                    StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
                    return;
                }
                
                userFields = dialog.CollectedInfo;
            }
            
            // Générer l'attestation
            var (success, markdown, error) = _attestationService.GenerateAttestation(
                attestationType,
                userFields,
                metadata
            );
            
            if (success)
            {
                // Afficher preview
                try
                {
                    var doc = MarkdownFlowDocumentConverter.MarkdownToFlowDocument(markdown);
                    AttestationPreviewText.Document = doc;
                }
                catch
                {
                    AttestationPreviewText.Document = new FlowDocument();
                }
                
                // Sauvegarder et exporter
                var (saveSuccess, saveMessage, mdPath, docxPath) = 
                    _attestationService.SaveAndExportAttestation(_selectedPatient.NomComplet, attestationType, markdown);
                
                if (saveSuccess)
                {
                    StatusTextBlock.Text = saveMessage;
                    StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
                    
                    // Recharger la liste
                    RefreshAttestationsList();
                    
                    // Afficher boutons action
                    ModifierAttestationButton.Visibility = Visibility.Visible;
                    ModifierAttestationButton.Tag = mdPath;
                    SupprimerAttestationButton.Visibility = Visibility.Visible;
                    SupprimerAttestationButton.Tag = mdPath;
                    ImprimerAttestationButton.Visibility = Visibility.Visible;
                    ImprimerAttestationButton.Tag = docxPath;
                }
                else
                {
                    MessageBox.Show(saveMessage, "Erreur", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            else
            {
                MessageBox.Show($"Erreur génération :\n\n{error}", "Erreur", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Erreur : {ex.Message}", "Erreur", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
    
    private void AttestationsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (AttestationsList.SelectedItem == null)
        {
            ModifierAttestationButton.Visibility = Visibility.Collapsed;
            SupprimerAttestationButton.Visibility = Visibility.Collapsed;
            ImprimerAttestationButton.Visibility = Visibility.Collapsed;
            AttestationPreviewText.IsReadOnly = true;
            AttestationPreviewText.Background = new SolidColorBrush(Color.FromRgb(250, 250, 250));
            return;
        }
        
        var item = AttestationsList.SelectedItem;
        var mdPathProp = item.GetType().GetProperty("MdPath");
        var docxPathProp = item.GetType().GetProperty("DocxPath");
        
        if (mdPathProp != null && docxPathProp != null)
        {
            var mdPath = mdPathProp.GetValue(item) as string;
            var docxPath = docxPathProp.GetValue(item) as string;
            
            // Afficher preview en lecture seule
            if (!string.IsNullOrEmpty(mdPath) && File.Exists(mdPath))
            {
                try
                {
                    var markdown = File.ReadAllText(mdPath);
                    var doc = MarkdownFlowDocumentConverter.MarkdownToFlowDocument(markdown);
                    AttestationPreviewText.Document = doc;
                    AttestationPreviewText.IsReadOnly = true;
                    AttestationPreviewText.Background = new SolidColorBrush(Color.FromRgb(250, 250, 250));
                    
                    // Stocker le chemin pour édition
                    _currentEditingFilePath = mdPath;
                }
                catch
                {
                    AttestationPreviewText.Document = new FlowDocument();
                }
            }
            
            // Afficher boutons
            ModifierAttestationButton.Visibility = Visibility.Visible;
            ModifierAttestationButton.Tag = mdPath;
            SupprimerAttestationButton.Visibility = Visibility.Visible;
            SupprimerAttestationButton.Tag = mdPath;
            ImprimerAttestationButton.Visibility = Visibility.Visible;
            ImprimerAttestationButton.Tag = docxPath;
        }
    }
    
    private void AttestationsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (AttestationsList.SelectedItem == null)
            return;
        
        var item = AttestationsList.SelectedItem;
        var docxPathProp = item.GetType().GetProperty("DocxPath");
        
        if (docxPathProp != null)
        {
            var docxPath = docxPathProp.GetValue(item) as string;
            
            if (!string.IsNullOrEmpty(docxPath) && File.Exists(docxPath))
            {
                try
                {
                    var psi = new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = docxPath,
                        UseShellExecute = true
                    };
                    System.Diagnostics.Process.Start(psi);
                    
                    StatusTextBlock.Text = "📄 Attestation ouverte dans le programme par défaut";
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
                MessageBox.Show("Fichier DOCX introuvable.", "Erreur", 
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }
    
    private void ModifierAttestationButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.Tag is string mdPath && File.Exists(mdPath))
        {
            try
            {
                // Charger le markdown
                var markdown = File.ReadAllText(mdPath);
                
                // Passer en mode édition
                AttestationPreviewText.IsReadOnly = false;
                AttestationPreviewText.Background = new SolidColorBrush(Colors.White);
                
                // Recharger le document pour permettre l'édition
                var doc = MarkdownFlowDocumentConverter.MarkdownToFlowDocument(markdown);
                AttestationPreviewText.Document = doc;
                
                // Stocker le chemin
                _currentEditingFilePath = mdPath;
                
                // Masquer Modifier, afficher les autres boutons
                ModifierAttestationButton.Visibility = Visibility.Collapsed;
                GenererAttestationButton.Content = "💾 Sauvegarder";
                GenererAttestationButton.IsEnabled = true;
                GenererAttestationButton.Background = new SolidColorBrush(Color.FromRgb(39, 174, 96)); // Vert
                
                StatusTextBlock.Text = "✏️ Mode édition activé - Modifiez puis sauvegardez";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erreur : {ex.Message}", "Erreur", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
    
    private void OuvrirAttestationButton_Click(object sender, RoutedEventArgs e)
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
                
                StatusTextBlock.Text = "📄 Attestation ouverte";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erreur ouverture : {ex.Message}", "Erreur", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
    
    private void SupprimerAttestationButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.Tag is string mdPath)
        {
            var result = MessageBox.Show(
                $"Supprimer cette attestation ?\n\n{Path.GetFileName(mdPath)}",
                "Confirmer",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning
            );
            
            if (result == MessageBoxResult.Yes)
            {
                try
                {
                    // Supprimer .md et .docx
                    if (File.Exists(mdPath))
                        File.Delete(mdPath);
                    
                    var docxPath = Path.ChangeExtension(mdPath, ".docx");
                    if (File.Exists(docxPath))
                        File.Delete(docxPath);
                    
                    StatusTextBlock.Text = "✅ Attestation supprimée";
                    StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
                    
                    RefreshAttestationsList();
                    
                    ModifierAttestationButton.Visibility = Visibility.Collapsed;
                    SupprimerAttestationButton.Visibility = Visibility.Collapsed;
                    ImprimerAttestationButton.Visibility = Visibility.Collapsed;
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Erreur suppression : {ex.Message}", "Erreur", 
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }
    }
    
    private void ImprimerAttestationButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.Tag is string docxPath && File.Exists(docxPath))
        {
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = docxPath,
                    Verb = "print",
                    UseShellExecute = true,
                    CreateNoWindow = true
                };
                System.Diagnostics.Process.Start(psi);
                
                StatusTextBlock.Text = "🖨️ Attestation envoyée à l'imprimante";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erreur impression : {ex.Message}", "Erreur", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
    
    private void SauvegarderAttestationModifiee()
    {
        if (_selectedPatient == null || _currentEditingFilePath == null)
        {
            MessageBox.Show("Aucune attestation en cours d'édition.", "Erreur", 
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        
        try
        {
            // Convertir FlowDocument → Markdown
            var markdown = MarkdownFlowDocumentConverter.FlowDocumentToMarkdown(AttestationPreviewText.Document);
            
            // Sauvegarder le fichier .md
            File.WriteAllText(_currentEditingFilePath, markdown);
            
            // Ré-exporter en DOCX avec signature
            var docxPath = Path.ChangeExtension(_currentEditingFilePath, ".docx");
            var (exportSuccess, exportMessage, _) = _letterService.ExportToDocx(
                _selectedPatient.NomComplet,
                markdown,
                _currentEditingFilePath
            );
            
            if (exportSuccess)
            {
                // Retour en mode lecture
                AttestationPreviewText.IsReadOnly = true;
                AttestationPreviewText.Background = new SolidColorBrush(Color.FromRgb(250, 250, 250));
                
                // Réafficher le bouton Modifier
                ModifierAttestationButton.Visibility = Visibility.Visible;
                
                // Restaurer le bouton Générer
                GenererAttestationButton.Content = "✨ Générer attestation";
                GenererAttestationButton.IsEnabled = false;
                GenererAttestationButton.Background = new SolidColorBrush(Color.FromRgb(155, 89, 182)); // Violet
                
                // Recharger la liste
                RefreshAttestationsList();
                
                StatusTextBlock.Text = "✅ Attestation sauvegardée et ré-exportée en DOCX";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
            }
            else
            {
                MessageBox.Show($"Sauvegardée mais erreur export DOCX :\n{exportMessage}", 
                    "Avertissement", MessageBoxButton.OK, MessageBoxImage.Warning);
                
                StatusTextBlock.Text = "⚠️ Sauvegardée mais erreur export DOCX";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Orange);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Erreur sauvegarde : {ex.Message}", "Erreur", 
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
    
    private void RefreshAttestationsList()
    {
        if (_selectedPatient == null)
        {
            AttestationsList.ItemsSource = null;
            return;
        }
        
        var attestations = _attestationService.GetAttestations(_selectedPatient.NomComplet);
        
        var items = attestations.Select(a => new {
            DateLabel = a.date.ToString("dd/MM/yyyy HH:mm"),
            TypeLabel = a.type,
            Preview = a.preview,
            MdPath = a.mdPath,
            DocxPath = a.docxPath
        }).ToList();
        
        AttestationsList.ItemsSource = items;
    }
    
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
                _documentService = new DocumentService(_openAIService);
            }
            
            _allDocuments = await _documentService.GetAllDocumentsAsync(_selectedPatient.DirectoryPath);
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
            var (exists, synthesisPath) = _documentService.GetExistingSynthesis(document, _selectedPatient.DirectoryPath);
            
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
            var (success, message) = await _documentService.DeleteDocumentAsync(document, _selectedPatient.DirectoryPath);
            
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
            
            // Afficher le bouton Enregistrer
            SaveSynthesisBtn.Visibility = Visibility.Visible;
            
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
            // Créer le dossier synthèses s'il n'existe pas
            var documentsDir = Path.Combine(_selectedPatient.DirectoryPath, "documents");
            var syntheseDir = Path.Combine(documentsDir, "syntheses");
            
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
    /// Charge la liste des ordonnances du patient
    /// </summary>
    private void LoadPatientOrdonnances()
    {
        if (_selectedPatient == null)
        {
            OrdonnancesList.ItemsSource = null;
            OrdonnancesCountLabel.Text = "0 ordonnances";
            return;
        }
        
        try
        {
            var ordonnances = _ordonnanceService.GetOrdonnances(_selectedPatient.NomComplet);
            
            OrdonnancesList.ItemsSource = ordonnances;
            
            var count = ordonnances.Count;
            OrdonnancesCountLabel.Text = count == 0 ? "0 ordonnances" :
                                        count == 1 ? "1 ordonnance" :
                                        $"{count} ordonnances";
        }
        catch (Exception ex)
        {
            StatusTextBlock.Text = $"❌ Erreur chargement ordonnances: {ex.Message}";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
            OrdonnancesList.ItemsSource = null;
            OrdonnancesCountLabel.Text = "0 ordonnances";
        }
    }
    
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
                    LoadPatientOrdonnances();
                    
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
        
        // Le tuple est : (DateTime date, string type, string preview, string mdPath, string? docxPath)
        // Utiliser un cast dynamique pour accéder aux éléments du tuple
        try
        {
            dynamic itemDynamic = OrdonnancesList.SelectedItem;
            var filePath = (string)itemDynamic.Item4;  // mdPath
            var docxPath = itemDynamic.Item5 as string;  // docxPath (peut être null)
            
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
        
        // Le tuple est : (DateTime date, string type, string preview, string mdPath, string? docxPath)
        // Utiliser un cast dynamique pour accéder aux éléments du tuple
        try
        {
            dynamic itemDynamic = OrdonnancesList.SelectedItem;
            var docxPath = itemDynamic.Item5 as string;  // docxPath
            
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

        // Le tuple est : (DateTime date, string type, string preview, string mdPath, string? docxPath)
        // Utiliser un cast dynamique pour accéder aux éléments du tuple
        string mdPath;
        try
        {
            dynamic itemDynamic = OrdonnancesList.SelectedItem;
            mdPath = (string)itemDynamic.Item4;  // mdPath
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Erreur : impossible de récupérer le chemin du fichier.\n\n{ex.Message}", "Erreur",
                MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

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
                    LoadPatientOrdonnances();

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
    
    // ===== SYNTHÈSE PATIENT =====
    
    /// <summary>
    /// Charge la synthèse du patient si elle existe
    /// </summary>
    private void LoadPatientSynthesis()
    {
        if (_selectedPatient == null)
        {
            SynthesisPreviewText.Document = new FlowDocument();
            LastSynthesisUpdateLabel.Text = "📅 Dernière mise à jour : Jamais";
            GenerateSynthesisButton.IsEnabled = false;
            return;
        }
        
        // Activer le bouton (un patient est sélectionné)
        GenerateSynthesisButton.IsEnabled = true;
        
        try
        {
            // Vérifier si une synthèse existe
            var synthesisPath = Path.Combine(_selectedPatient.DirectoryPath, "synthese.md");
            
            if (File.Exists(synthesisPath))
            {
                // Charger et afficher la synthèse
                var synthesisContent = File.ReadAllText(synthesisPath);
                
                // Convertir Markdown en FlowDocument
                try
                {
                    SynthesisPreviewText.Document = MarkdownFlowDocumentConverter.MarkdownToFlowDocument(synthesisContent);
                }
                catch
                {
                    // En cas d'erreur, afficher en texte brut
                    var doc = new FlowDocument();
                    doc.Blocks.Add(new Paragraph(new Run(synthesisContent)));
                    SynthesisPreviewText.Document = doc;
                }
                
                // Afficher la date de dernière modification
                var fileInfo = new FileInfo(synthesisPath);
                LastSynthesisUpdateLabel.Text = $"📅 Dernière mise à jour : {fileInfo.LastWriteTime:dd/MM/yyyy HH:mm}";
            }
            else
            {
                // Pas de synthèse → Message par défaut
                var doc = new FlowDocument();
                var para = new Paragraph(new Run("Aucune synthèse disponible pour ce patient.\n\nCliquez sur 'Générer/Actualiser Synthèse' pour créer une synthèse globale."))
                {
                    Foreground = new SolidColorBrush(Color.FromRgb(149, 165, 166)),
                    FontSize = 13
                };
                doc.Blocks.Add(para);
                SynthesisPreviewText.Document = doc;
                
                LastSynthesisUpdateLabel.Text = "📅 Dernière mise à jour : Jamais";
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[LoadPatientSynthesis] Erreur: {ex.Message}");
            SynthesisPreviewText.Document = new FlowDocument();
            LastSynthesisUpdateLabel.Text = "📅 Dernière mise à jour : Erreur";
        }
    }
    
    /// <summary>
    /// Génère ou actualise la synthèse du patient avec logique smart (incrémentale)
    /// </summary>
    private async void GenerateSynthesisButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedPatient == null)
        {
            MessageBox.Show("Veuillez d'abord sélectionner un patient.", "Information",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        
        try
        {
            // Désactiver le bouton pendant la génération
            GenerateSynthesisButton.IsEnabled = false;
            GenerateSynthesisButton.Content = "⏳ Analyse en cours...";
            
            StatusTextBlock.Text = "⏳ Analyse du dossier patient...";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Blue);
            
            // ÉTAPE 1 : Vérifier si une mise à jour est nécessaire
            var (needsUpdate, newItems, lastSynthesisDate) = _synthesisService.CheckForUpdates(_selectedPatient.DirectoryPath);
            
            if (!needsUpdate)
            {
                // Synthèse déjà à jour
                MessageBox.Show(
                    "✅ La synthèse est déjà à jour !\n\n" +
                    $"Dernière mise à jour : {lastSynthesisDate:dd/MM/yyyy HH:mm}\n\n" +
                    "Aucun nouveau contenu détecté depuis la dernière génération.",
                    "Synthèse à jour",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information
                );
                
                StatusTextBlock.Text = "✓ Synthèse déjà à jour";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
                return;
            }
            
            // Message de chargement
            var loadingDoc = new FlowDocument();
            var loadingPara = new Paragraph(new Run(
                lastSynthesisDate == null
                    ? "⏳ Génération de la synthèse complète du patient...\n\nCela peut prendre quelques instants."
                    : $"⏳ Mise à jour incrémentale de la synthèse...\n\n{newItems.Count} nouveau(x) élément(s) détecté(s).\n\nCela peut prendre quelques instants."
            ))
            {
                Foreground = new SolidColorBrush(Color.FromRgb(52, 152, 219)),
                FontSize = 13
            };
            loadingDoc.Blocks.Add(loadingPara);
            SynthesisPreviewText.Document = loadingDoc;
            
            string synthesisMarkdown;
            bool success;
            string? error;
            
            if (lastSynthesisDate == null)
            {
                // GÉNÉRATION COMPLÈTE (première fois)
                GenerateSynthesisButton.Content = "⏳ Génération complète...";
                StatusTextBlock.Text = "⏳ Génération complète de la synthèse...";
                
                (success, synthesisMarkdown, error) = await _synthesisService.GenerateCompleteSynthesisAsync(
                    _selectedPatient.NomComplet,
                    _selectedPatient.DirectoryPath
                );
            }
            else
            {
                // MISE À JOUR INCRÉMENTALE
                GenerateSynthesisButton.Content = "⏳ Mise à jour incrémentale...";
                StatusTextBlock.Text = $"⏳ Mise à jour incrémentale ({newItems.Count} nouveaux éléments)...";
                
                // Charger la synthèse existante
                var synthesisPath = Path.Combine(_selectedPatient.DirectoryPath, "synthese.md");
                var existingSynthesis = File.Exists(synthesisPath) ? File.ReadAllText(synthesisPath) : "";
                
                (success, synthesisMarkdown, error) = await _synthesisService.UpdateSynthesisIncrementallyAsync(
                    _selectedPatient.NomComplet,
                    _selectedPatient.DirectoryPath,
                    existingSynthesis,
                    newItems
                );
            }
            
            if (success && !string.IsNullOrEmpty(synthesisMarkdown))
            {
                // Sauvegarder la synthèse
                var (saveSuccess, saveMessage) = _synthesisService.SaveSynthesis(
                    _selectedPatient.DirectoryPath,
                    synthesisMarkdown
                );
                
                if (saveSuccess)
                {
                    // Afficher la synthèse
                    try
                    {
                        // Nettoyer le YAML avant affichage
                        var cleanedSynthesis = synthesisMarkdown;
                        if (synthesisMarkdown.TrimStart().StartsWith("---"))
                        {
                            var lines = synthesisMarkdown.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
                            var yamlEndIndex = 0;
                            bool inYaml = false;
                            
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
                                cleanedSynthesis = string.Join("\n", lines.Skip(yamlEndIndex)).TrimStart();
                            }
                        }
                        
                        SynthesisPreviewText.Document = MarkdownFlowDocumentConverter.MarkdownToFlowDocument(cleanedSynthesis);
                    }
                    catch
                    {
                        var doc = new FlowDocument();
                        doc.Blocks.Add(new Paragraph(new Run(synthesisMarkdown)));
                        SynthesisPreviewText.Document = doc;
                    }
                    
                    // Mettre à jour le label
                    LastSynthesisUpdateLabel.Text = $"📅 Dernière mise à jour : {DateTime.Now:dd/MM/yyyy HH:mm}";
                    
                    // Message de succès
                    var successMessage = lastSynthesisDate == null
                        ? "✅ Synthèse complète générée avec succès !"
                        : $"✅ Synthèse mise à jour avec succès !\n\n{newItems.Count} nouveau(x) élément(s) intégré(s).";
                    
                    MessageBox.Show(successMessage, "Succès", MessageBoxButton.OK, MessageBoxImage.Information);
                    
                    StatusTextBlock.Text = lastSynthesisDate == null 
                        ? "✅ Synthèse complète générée"
                        : $"✅ Synthèse mise à jour ({newItems.Count} éléments)";
                    StatusTextBlock.Foreground = new SolidColorBrush(Colors.Green);
                }
                else
                {
                    MessageBox.Show($"Erreur lors de la sauvegarde :\n\n{saveMessage}", 
                        "Erreur", MessageBoxButton.OK, MessageBoxImage.Error);
                    
                    StatusTextBlock.Text = "❌ Erreur sauvegarde";
                    StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
                }
            }
            else
            {
                MessageBox.Show($"Erreur lors de la génération :\n\n{error}", 
                    "Erreur", MessageBoxButton.OK, MessageBoxImage.Error);
                
                StatusTextBlock.Text = $"❌ {error}";
                StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Erreur lors de la génération de la synthèse :\n\n{ex.Message}", 
                "Erreur", MessageBoxButton.OK, MessageBoxImage.Error);
            
            StatusTextBlock.Text = $"❌ Erreur: {ex.Message}";
            StatusTextBlock.Foreground = new SolidColorBrush(Colors.Red);
        }
        finally
        {
            // Réactiver le bouton
            GenerateSynthesisButton.IsEnabled = true;
            GenerateSynthesisButton.Content = "🔄 Générer/Actualiser Synthèse";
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
