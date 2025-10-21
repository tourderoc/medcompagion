using System;

namespace MedCompanion.Models
{
    /// <summary>
    /// Métadonnées d'un patient stockées dans patient.json
    /// </summary>
    public class PatientMetadata
    {
        public string Prenom { get; set; } = string.Empty;
        public string Nom { get; set; } = string.Empty;
        public string? Dob { get; set; }  // Format: YYYY-MM-DD
        public string? Sexe { get; set; }  // H ou F
        public string? Ecole { get; set; }  // École/Établissement
        public string? Classe { get; set; }  // Classe/Niveau
        
        // Propriétés calculées (non sérialisées)
        public string NomComplet => $"{Prenom} {Nom}";
        
        public string? DobFormatted
        {
            get
            {
                if (string.IsNullOrEmpty(Dob) || !DateTime.TryParse(Dob, out var date))
                    return null;
                return date.ToString("dd/MM/yyyy");
            }
        }
        
        public int? Age
        {
            get
            {
                if (string.IsNullOrEmpty(Dob) || !DateTime.TryParse(Dob, out var dob))
                    return null;
                
                var today = DateTime.Today;
                var age = today.Year - dob.Year;
                if (dob.Date > today.AddYears(-age))
                    age--;
                
                return age;
            }
        }
        
        public string DisplayLabel
        {
            get
            {
                var label = NomComplet;
                if (!string.IsNullOrEmpty(DobFormatted))
                {
                    label += $" – {DobFormatted}";
                    if (Age.HasValue)
                        label += $" ({Age} ans)";
                }
                return label;
            }
        }
    }
    
    /// <summary>
    /// Entrée d'index pour la recherche rapide
    /// </summary>
    public class PatientIndexEntry
    {
        public string Id { get; set; } = string.Empty;  // Nom_Prenom
        public string Prenom { get; set; } = string.Empty;
        public string Nom { get; set; } = string.Empty;
        public string? Dob { get; set; }
        public string? Sexe { get; set; }
        public string DirectoryPath { get; set; } = string.Empty;
        
        public string NomComplet => $"{Prenom} {Nom}";
        
        public int? Age
        {
            get
            {
                if (string.IsNullOrEmpty(Dob) || !DateTime.TryParse(Dob, out var dob))
                    return null;
                
                var today = DateTime.Today;
                var age = today.Year - dob.Year;
                if (dob.Date > today.AddYears(-age))
                    age--;
                
                return age;
            }
        }
        
        public string? DobFormatted
        {
            get
            {
                if (string.IsNullOrEmpty(Dob) || !DateTime.TryParse(Dob, out var date))
                    return null;
                return date.ToString("dd/MM/yyyy");
            }
        }
        
        public string DisplayLabel
        {
            get
            {
                var label = $"{Nom} {Prenom}";
                if (!string.IsNullOrEmpty(DobFormatted))
                {
                    label += $" – {DobFormatted}";
                    if (Age.HasValue)
                        label += $" ({Age} ans)";
                }
                return label;
            }
        }
    }
}
