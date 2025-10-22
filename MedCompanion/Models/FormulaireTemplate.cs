using System;
using System.Collections.Generic;

namespace MedCompanion.Models
{
    /// <summary>
    /// Représente un modèle de formulaire (MDPH, PAI, etc.)
    /// </summary>
    public class FormulaireTemplate
    {
        /// <summary>
        /// Identifiant unique du formulaire (ex: "MDPH", "PAI")
        /// </summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>
        /// Nom d'affichage du formulaire
        /// </summary>
        public string Nom { get; set; } = string.Empty;

        /// <summary>
        /// Chemin relatif vers le PDF vierge
        /// </summary>
        public string PdfPath { get; set; } = string.Empty;

        /// <summary>
        /// Description du formulaire
        /// </summary>
        public string Description { get; set; } = string.Empty;

        /// <summary>
        /// Nombre de fois que ce formulaire a été utilisé
        /// </summary>
        public int UsageCount { get; set; } = 0;

        /// <summary>
        /// Date de dernière utilisation
        /// </summary>
        public DateTime? LastUsedDate { get; set; }

        /// <summary>
        /// Mapping des champs du PDF vers les données patient
        /// Format : { "champPdf": "propriétéPatient" }
        /// </summary>
        public Dictionary<string, string> FieldsMapping { get; set; } = new();

        /// <summary>
        /// Indique si le formulaire est actif
        /// </summary>
        public bool IsActive { get; set; } = true;
    }

    /// <summary>
    /// Représente un formulaire rempli pour un patient
    /// </summary>
    public class FormulaireRempli
    {
        /// <summary>
        /// ID du formulaire (référence au template)
        /// </summary>
        public string FormulaireId { get; set; } = string.Empty;

        /// <summary>
        /// Nom du formulaire
        /// </summary>
        public string FormulaireNom { get; set; } = string.Empty;

        /// <summary>
        /// Identifiant du patient (NOM_Prenom)
        /// </summary>
        public string PatientId { get; set; } = string.Empty;

        /// <summary>
        /// Date de création du formulaire rempli
        /// </summary>
        public DateTime DateCreation { get; set; } = DateTime.Now;

        /// <summary>
        /// Chemin vers le PDF rempli
        /// </summary>
        public string FilePath { get; set; } = string.Empty;

        /// <summary>
        /// Données utilisées pour remplir le formulaire
        /// </summary>
        public Dictionary<string, string> Data { get; set; } = new();

        /// <summary>
        /// Statut du formulaire (Brouillon, Validé, Envoyé)
        /// </summary>
        public string Status { get; set; } = "Brouillon";
    }
}
