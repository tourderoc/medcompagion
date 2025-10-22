using System.Collections.Generic;

namespace MedCompanion.Models
{
    /// <summary>
    /// Configuration du mapping des champs pour un formulaire
    /// </summary>
    public class FormulaireFieldMapping
    {
        public string Name { get; set; } = string.Empty;
        public string PdfTemplate { get; set; } = string.Empty;
        public List<FormFieldDefinition> Fields { get; set; } = new();
    }

    /// <summary>
    /// Définition d'un champ à remplir dans le PDF
    /// </summary>
    public class FormFieldDefinition
    {
        public string Id { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public double X { get; set; }
        public double Y { get; set; }
        public int Page { get; set; }
        public int FontSize { get; set; } = 10;
        public string DataPath { get; set; } = string.Empty;
        public bool Required { get; set; }
    }

    /// <summary>
    /// Configuration complète des formulaires
    /// </summary>
    public class FormulaireMappingConfig
    {
        public Dictionary<string, FormulaireFieldMapping> Mappings { get; set; } = new();
    }
}
