using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows.Documents;
using System.Windows.Input;
using MedCompanion.Commands;
using MedCompanion.Services;

namespace MedCompanion.ViewModels
{
    /// <summary>
    /// ViewModel pour la gestion des notes cliniques
    /// </summary>
    public class NoteViewModel : ViewModelBase
    {
        private readonly StorageService _storageService;
        private readonly OpenAIService _openAIService;
        private string? _currentPatientName;
        private string? _currentEditingFilePath;

        // ===== PROPRIÉTÉS =====

        private string _rawNoteText = string.Empty;
        public string RawNoteText
        {
            get => _rawNoteText;
            set
            {
                if (SetProperty(ref _rawNoteText, value))
                {
                    // Activer le bouton Structurer si du texte est présent
                    ((RelayCommand)StructurerCommand).RaiseCanExecuteChanged();
                }
            }
        }

        private FlowDocument _structuredNoteDocument = new FlowDocument();
        public FlowDocument StructuredNoteDocument
        {
            get => _structuredNoteDocument;
            set => SetProperty(ref _structuredNoteDocument, value);
        }

        private bool _isStructuredNoteReadOnly = true;
        public bool IsStructuredNoteReadOnly
        {
            get => _isStructuredNoteReadOnly;
            set => SetProperty(ref _isStructuredNoteReadOnly, value);
        }

        private bool _isModifierButtonVisible = false;
        public bool IsModifierButtonVisible
        {
            get => _isModifierButtonVisible;
            set => SetProperty(ref _isModifierButtonVisible, value);
        }

        private bool _isSupprimerButtonVisible = false;
        public bool IsSupprimerButtonVisible
        {
            get => _isSupprimerButtonVisible;
            set => SetProperty(ref _isSupprimerButtonVisible, value);
        }

        private bool _isSauvegarderButtonEnabled = false;
        public bool IsSauvegarderButtonEnabled
        {
            get => _isSauvegarderButtonEnabled;
            set => SetProperty(ref _isSauvegarderButtonEnabled, value);
        }

        private ObservableCollection<NoteItem> _notes = new ObservableCollection<NoteItem>();
        public ObservableCollection<NoteItem> Notes
        {
            get => _notes;
            set => SetProperty(ref _notes, value);
        }

        private NoteItem? _selectedNote;
        public NoteItem? SelectedNote
        {
            get => _selectedNote;
            set
            {
                if (SetProperty(ref _selectedNote, value))
                {
                    if (value != null)
                    {
                        LoadNoteContent(value.FilePath);
                    }
                }
            }
        }

        // ===== COMMANDES =====

        public ICommand StructurerCommand { get; }
        public ICommand SaveCommand { get; }
        public ICommand EditCommand { get; }
        public ICommand DeleteCommand { get; }

        // ===== ÉVÉNEMENTS =====

        public event EventHandler<string>? StatusMessageChanged;
        public event EventHandler? NotesListRefreshRequested;

        // ===== CONSTRUCTEUR =====

        public NoteViewModel(
            StorageService storageService,
            OpenAIService openAIService)
        {
            _storageService = storageService ?? throw new ArgumentNullException(nameof(storageService));
            _openAIService = openAIService ?? throw new ArgumentNullException(nameof(openAIService));

            // Initialiser les commandes
            StructurerCommand = new RelayCommand(
                execute: _ => StructurerNoteAsync(),
                canExecute: _ => !string.IsNullOrWhiteSpace(RawNoteText) && !string.IsNullOrEmpty(_currentPatientName)
            );

            SaveCommand = new RelayCommand(
                execute: _ => SaveNote(),
                canExecute: _ => IsSauvegarderButtonEnabled
            );

            EditCommand = new RelayCommand(
                execute: _ => EnterEditMode(),
                canExecute: _ => _currentEditingFilePath != null
            );

            DeleteCommand = new RelayCommand(
                execute: _ => DeleteNote(),
                canExecute: _ => _currentEditingFilePath != null
            );
        }

        // ===== MÉTHODES PUBLIQUES =====

        /// <summary>
        /// Charge les notes d'un patient
        /// </summary>
        public void LoadNotes(string patientName, PatientIndexService patientIndex)
        {
            _currentPatientName = patientName;

            try
            {
                // Récupérer l'ID patient depuis le nom complet
                var patient = patientIndex.GetAllPatients()
                    .FirstOrDefault(p => p.NomComplet == patientName);

                if (patient == null)
                {
                    Notes.Clear();
                    return;
                }

                // Récupérer les notes
                var notes = patientIndex.GetPatientNotes(patient.Id);

                Notes.Clear();
                foreach (var note in notes)
                {
                    Notes.Add(new NoteItem
                    {
                        FilePath = note.filePath,
                        Date = note.date,
                        DateLabel = note.date.ToString("dd/MM/yyyy HH:mm"),
                        Preview = note.preview
                    });
                }
            }
            catch (Exception ex)
            {
                RaiseStatusMessage($"❌ Erreur chargement notes: {ex.Message}");
            }
        }

        /// <summary>
        /// Réinitialise l'interface (nouveau patient ou déselection)
        /// </summary>
        public void Reset()
        {
            RawNoteText = string.Empty;
            StructuredNoteDocument = new FlowDocument();
            IsStructuredNoteReadOnly = true;
            IsModifierButtonVisible = false;
            IsSupprimerButtonVisible = false;
            IsSauvegarderButtonEnabled = false;
            _currentEditingFilePath = null;
            _currentPatientName = null;
            Notes.Clear();
            SelectedNote = null;
        }

        // ===== MÉTHODES PRIVÉES =====

        /// <summary>
        /// Charge le contenu d'une note sélectionnée
        /// </summary>
        private void LoadNoteContent(string filePath)
        {
            try
            {
                var content = System.IO.File.ReadAllText(filePath);

                // Nettoyer le YAML
                var cleanedContent = CleanYamlFromMarkdown(content);

                // Stocker le fichier en cours d'édition
                _currentEditingFilePath = filePath;

                // Mode lecture seule
                IsStructuredNoteReadOnly = true;

                // Convertir en FlowDocument (sera fait par un converter dans le code-behind)
                // Le ViewModel stocke juste l'état, pas la conversion Markdown→FlowDocument
                
                // Afficher boutons
                IsModifierButtonVisible = true;
                IsSupprimerButtonVisible = true;
                IsSauvegarderButtonEnabled = false;

                RaiseStatusMessage("📄 Note chargée");

                // Déclencher un événement pour que MainWindow charge le contenu
                NoteContentLoaded?.Invoke(this, (filePath, cleanedContent));
            }
            catch (Exception ex)
            {
                RaiseStatusMessage($"❌ Erreur lecture: {ex.Message}");
            }
        }

        /// <summary>
        /// Événement déclenché quand une note est chargée
        /// </summary>
        public event EventHandler<(string filePath, string content)>? NoteContentLoaded;

        /// <summary>
        /// Structure une note avec l'IA
        /// </summary>
        private async void StructurerNoteAsync()
        {
            if (string.IsNullOrEmpty(_currentPatientName))
                return;

            try
            {
                RaiseStatusMessage("⏳ Structuration en cours...");

                var (success, result) = await _openAIService.StructurerNoteAsync(
                    _currentPatientName,
                    RawNoteText.Trim()
                );

                if (success)
                {
                    // Réinitialiser le fichier (nouvelle note)
                    _currentEditingFilePath = null;

                    // Mode édition direct
                    IsStructuredNoteReadOnly = false;

                    // Masquer Modifier, activer Sauvegarder
                    IsModifierButtonVisible = false;
                    IsSauvegarderButtonEnabled = true;

                    RaiseStatusMessage("✓ Note structurée avec succès");

                    // Déclencher événement pour que MainWindow affiche le résultat
                    NoteStructured?.Invoke(this, result);
                }
                else
                {
                    RaiseStatusMessage($"❌ {result}");
                }
            }
            catch (Exception ex)
            {
                RaiseStatusMessage($"❌ {ex.Message}");
            }
        }

        /// <summary>
        /// Événement déclenché quand une note est structurée
        /// </summary>
        public event EventHandler<string>? NoteStructured;

        /// <summary>
        /// Sauvegarde la note
        /// </summary>
        private void SaveNote()
        {
            if (string.IsNullOrEmpty(_currentPatientName))
                return;

            try
            {
                // Déclencher événement pour que MainWindow convertisse le FlowDocument en Markdown
                NoteSaveRequested?.Invoke(this, _currentEditingFilePath);
            }
            catch (Exception ex)
            {
                RaiseStatusMessage($"❌ {ex.Message}");
            }
        }

        /// <summary>
        /// Événement déclenché pour demander la sauvegarde
        /// </summary>
        public event EventHandler<string?>? NoteSaveRequested;

        /// <summary>
        /// Complète la sauvegarde après conversion Markdown (appelé par MainWindow)
        /// </summary>
        public void CompleteSave(string markdown)
        {
            if (string.IsNullOrEmpty(_currentPatientName))
                return;

            try
            {
                bool success;
                string message;

                if (_currentEditingFilePath != null)
                {
                    // Mise à jour fichier existant
                    (success, message) = _storageService.UpdateStructuredNote(_currentEditingFilePath, markdown);
                }
                else
                {
                    // Nouveau fichier
                    string? filePath;
                    (success, message, filePath) = _storageService.SaveStructuredNote(_currentPatientName, markdown);

                    if (success && filePath != null)
                    {
                        _currentEditingFilePath = filePath;
                    }
                }

                if (success)
                {
                    // Reset automatique après sauvegarde
                    RawNoteText = string.Empty;
                    StructuredNoteDocument = new FlowDocument();
                    IsStructuredNoteReadOnly = true;
                    IsModifierButtonVisible = false;
                    IsSupprimerButtonVisible = false;
                    IsSauvegarderButtonEnabled = false;
                    _currentEditingFilePath = null;
                    SelectedNote = null;

                    RaiseStatusMessage(message + " ✓ Prêt pour une nouvelle note");

                    // Recharger liste
                    NotesListRefreshRequested?.Invoke(this, EventArgs.Empty);
                }
                else
                {
                    RaiseStatusMessage($"❌ {message}");
                }
            }
            catch (Exception ex)
            {
                RaiseStatusMessage($"❌ {ex.Message}");
            }
        }

        /// <summary>
        /// Passe en mode édition
        /// </summary>
        private void EnterEditMode()
        {
            IsStructuredNoteReadOnly = false;
            IsModifierButtonVisible = false;
            IsSupprimerButtonVisible = false;
            IsSauvegarderButtonEnabled = true;

            RaiseStatusMessage("✏️ Mode édition activé");
        }

        /// <summary>
        /// Supprime la note courante
        /// </summary>
        private void DeleteNote()
        {
            if (_currentEditingFilePath == null)
                return;

            // Déclencher événement pour que MainWindow affiche la confirmation
            NoteDeleteRequested?.Invoke(this, _currentEditingFilePath);
        }

        /// <summary>
        /// Événement déclenché pour demander la suppression
        /// </summary>
        public event EventHandler<string>? NoteDeleteRequested;

        /// <summary>
        /// Complète la suppression (appelé par MainWindow après confirmation)
        /// </summary>
        public void CompleteDelete()
        {
            if (_currentEditingFilePath == null)
                return;

            try
            {
                var (success, message) = _storageService.DeleteStructuredNote(_currentEditingFilePath);

                if (success)
                {
                    // Réinitialiser l'interface
                    _currentEditingFilePath = null;
                    StructuredNoteDocument = new FlowDocument();
                    IsStructuredNoteReadOnly = true;
                    IsModifierButtonVisible = false;
                    IsSupprimerButtonVisible = false;
                    IsSauvegarderButtonEnabled = false;
                    SelectedNote = null;

                    RaiseStatusMessage(message);

                    // Recharger liste
                    NotesListRefreshRequested?.Invoke(this, EventArgs.Empty);
                }
                else
                {
                    RaiseStatusMessage($"❌ {message}");
                }
            }
            catch (Exception ex)
            {
                RaiseStatusMessage($"❌ {ex.Message}");
            }
        }

        /// <summary>
        /// Nettoie le YAML d'un contenu Markdown
        /// </summary>
        private string CleanYamlFromMarkdown(string content)
        {
            if (string.IsNullOrWhiteSpace(content))
                return content;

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
                return string.Join("\n", lines.Skip(yamlEndIndex)).TrimStart();
            }

            return content;
        }

        /// <summary>
        /// Déclenche un message de statut
        /// </summary>
        private void RaiseStatusMessage(string message)
        {
            StatusMessageChanged?.Invoke(this, message);
        }
    }

    /// <summary>
    /// Représente un élément de note dans la liste
    /// </summary>
    public class NoteItem : INotifyPropertyChanged
    {
        public string FilePath { get; set; } = string.Empty;
        public DateTime Date { get; set; }
        public string DateLabel { get; set; } = string.Empty;
        public string Preview { get; set; } = string.Empty;

        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
