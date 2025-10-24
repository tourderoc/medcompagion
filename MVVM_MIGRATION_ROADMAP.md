# 🗺️ Feuille de Route - Migration MVVM MedCompanion

## 📊 Vue d'ensemble du Projet

**Objectif Global** : Migrer progressivement l'application vers l'architecture MVVM  
**Date de début** : 24/10/2025  
**Statut actuel** : Étape 1 complétée ✅

---

## ✅ ÉTAPE 1 : Architecture MVVM de Base [TERMINÉE]

### Actions Réalisées
1. ✅ Création de `ObservableObject.cs` (base INotifyPropertyChanged)
2. ✅ Création de `RelayCommand.cs` (implémentation ICommand)
3. ✅ Création de `ViewModelBase.cs` (classe parente ViewModels)
4. ✅ Création de `PatientSearchViewModel.cs` (200+ lignes)
5. ✅ Intégration dans MainWindow.xaml.cs
6. ✅ Configuration DataContext pour SearchBox
7. ✅ Binding XAML : SearchBox.Text → PatientSearchViewModel.SearchText

### Fichiers Créés
- `MedCompanion/Helpers/ObservableObject.cs`
- `MedCompanion/Commands/RelayCommand.cs`
- `MedCompanion/ViewModels/ViewModelBase.cs`
- `MedCompanion/ViewModels/PatientSearchViewModel.cs`

### Fichiers Modifiés
- `MedCompanion/MainWindow.xaml.cs` (lignes ~40, ~169, ~172)
- `MedCompanion/MainWindow.xaml` (binding SearchBox)

### Commits Git Effectués
1. `Add MVVM base architecture (ObservableObject, RelayCommand, ViewModelBase, PatientSearchViewModel)`
2. `Integrate PatientSearchViewModel in MainWindow code-behind`
3. `Add XAML binding: SearchBox.Text to PatientSearchViewModel.SearchText`
4. `Configure DataContext for SearchBox to bind to PatientSearchViewModel`

### Tests
✅ Compilation : 0 erreur  
✅ Application : Fonctionne normalement  
⚠️ État hybride : Ancien ET nouveau code coexistent

---

## 🔄 ÉTAPE 2 : Finaliser PatientSearchViewModel [EN COURS]

### Objectif
Remplacer complètement l'ancien code par le nouveau système MVVM pour la recherche patient

### Phase 1 : Bindings XAML Manquants
- [ ] Binding `SuggestPopup.IsOpen` → `PatientSearchViewModel.IsPopupOpen`
- [ ] Binding `SuggestList.ItemsSource` → `PatientSearchViewModel.Suggestions`
- [ ] Binding `SuggestList.SelectedIndex` → `PatientSearchViewModel.SelectedSuggestionIndex`

### Phase 2 : Remplacement Event Handlers par Commands
- [ ] Remplacer `ValidateBtn_Click` par `Command="{Binding ValidateCommand}"`
- [ ] (Optionnel) Gérer navigation clavier via ViewModel

### Phase 3 : Nettoyage Ancien Code
- [ ] Commenter les méthodes obsolètes dans MainWindow.xaml.cs :
  - `SearchBox_TextChanged`
  - `SuggestList_SelectionChanged`
  - `ValidateBtn_Click`
- [ ] Supprimer les variables obsolètes :
  - `_currentSuggestions`
  - `_selectedSuggestionIndex`

### Phase 4 : Tests Complets
- [ ] Test recherche basique (3+ caractères)
- [ ] Test sélection suggestion (clic)
- [ ] Test navigation clavier (flèches Haut/Bas)
- [ ] Test bouton Valider
- [ ] Test création nouveau patient

### Phase 5 : Finalisation
- [ ] Commit Git avec message descriptif
- [ ] Vérifier que tout compile sans erreur
- [ ] Marquer l'étape 2 comme complétée

---

## 📝 ÉTAPE 3 : NoteViewModel [À VENIR]

### Objectif
Extraire la gestion des notes cliniques dans un ViewModel dédié

### Fonctionnalités à Migrer
- Texte note brute (RawNoteText)
- Texte note structurée (StructuredNoteText)
- Commande Structurer
- Commande Sauvegarder
- Commande Modifier/Supprimer
- Liste des notes du patient

### Fichiers à Créer
- `MedCompanion/ViewModels/NoteViewModel.cs`

### Durée Estimée
2-3 heures

---

## 📄 ÉTAPE 4 : LetterViewModel [À VENIR]

### Objectif
Extraire la gestion des courriers dans un ViewModel dédié

### Fonctionnalités à Migrer
- Sélecteur modèle courrier
- Zone édition courrier
- Commandes (Modifier, Sauvegarder, Imprimer, Supprimer)
- Liste des courriers du patient

### Fichiers à Créer
- `MedCompanion/ViewModels/LetterViewModel.cs`

### Durée Estimée
2-3 heures

---

## 🎯 ÉTAPES FUTURES

### Priorité Moyenne
- ChatViewModel (gestion chat IA)
- AttestationViewModel (gestion attestations)
- DocumentViewModel (gestion documents)

### Priorité Basse
- FormulairesViewModel
- OrdonnanceViewModel
- SynthesisViewModel

---

## 📊 Indicateurs de Progression

| Étape | Statut | Progression | Durée |
|-------|--------|-------------|-------|
| 1. Base MVVM | ✅ Terminé | 100% | 2h |
| 2. Finaliser Recherche | 🔄 En cours | 0% | 1-2h |
| 3. NoteViewModel | ⏳ À venir | 0% | 2-3h |
| 4. LetterViewModel | ⏳ À venir | 0% | 2-3h |
| **TOTAL** | | **12-15%** | **~10h** |

---

## ⚠️ Points d'Attention

### Risques Identifiés
1. **Conflit ancien/nouveau code** : Bien tester après chaque modification
2. **MainWindow trop volumineux** : Fichier de 5700+ lignes difficile à manipuler
3. **Bindings XAML complexes** : Nécessite attention aux détails

### Bonnes Pratiques Adoptées
✅ Commits Git fréquents  
✅ Tests après chaque modification  
✅ Migration progressive (pas de "big bang")  
✅ Conservation de l'ancien code pendant transition

---

## 📝 Notes Techniques

### Architecture Actuelle
- **Pattern** : MVVM (Model-View-ViewModel)
- **Framework** : WPF (.NET 8)
- **Binding** : Two-way avec UpdateSourceTrigger=PropertyChanged
- **Commands** : ICommand via RelayCommand

### Décisions Architecturales
1. Utiliser `ObservableObject` comme classe de base (pas de framework externe)
2. Garder l'ancien code en parallèle pendant migration
3. Un ViewModel par fonctionnalité majeure
4. Event handlers pour communication ViewModel → View

---

## 🔗 Ressources

### Documentation Créée
- Ce fichier (MVVM_MIGRATION_ROADMAP.md)

### Commits Git
- Voir section "Commits Git Effectués" de chaque étape

---

**Dernière mise à jour** : 24/10/2025 12:17  
**Maintenu par** : Migration MVVM Progressive
