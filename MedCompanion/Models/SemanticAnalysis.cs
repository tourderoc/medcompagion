using System.Collections.Generic;

namespace MedCompanion.Models
{
    /// <summary>
    /// Représente l'analyse sémantique d'un document médical
    /// Utilisé pour classifier et catégoriser les documents
    /// </summary>
    public class SemanticAnalysis
    {
        /// <summary>
        /// Ton du document (ex: "formel", "bienveillant", "technique", "institutionnel")
        /// </summary>
        public string Tone { get; set; }
        
        /// <summary>
        /// Public cible (ex: "ecole", "parents", "medecin", "MDPH", "institution")
        /// </summary>
        public string Audience { get; set; }
        
        /// <summary>
        /// Tranche d'âge concernée (ex: "0-3", "3-6", "6-12", "12-18", "adulte")
        /// </summary>
        public string AgeGroup { get; set; }
        
        /// <summary>
        /// Type de document (ex: "courrier", "attestation", "compte-rendu", "note", "certificat")
        /// </summary>
        public string DocType { get; set; }
        
        /// <summary>
        /// Mots-clés cliniques identifiés dans le document
        /// </summary>
        public List<string> ClinicalKeywords { get; set; }
        
        /// <summary>
        /// Sections détectées dans le document avec leur description
        /// Clé = nom de la section (ex: "intro", "diagnostic", "recommandations")
        /// Valeur = description de la section
        /// </summary>
        public Dictionary<string, string> Sections { get; set; }
        
        /// <summary>
        /// Constructeur par défaut
        /// </summary>
        public SemanticAnalysis()
        {
            ClinicalKeywords = new List<string>();
            Sections = new Dictionary<string, string>();
        }
    }
}
