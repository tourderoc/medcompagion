using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using MedCompanion.Models;

namespace MedCompanion.Services
{
    /// <summary>
    /// Service de détection d'intents pour la génération intelligente de courriers
    /// Détecte simplement le mot "courrier" pour ouvrir le sélecteur de modèles
    /// </summary>
    public class IntentDetectionService
    {
        // Liste des mots-clés qui déclenchent le sélecteur de modèles
        private readonly List<string> _letterKeywords = new List<string>
        {
            "courrier",
            "lettre"
        };

        public IntentDetectionService()
        {
        }

        /// <summary>
        /// Détecte si le message demande un courrier (simple détection du mot "courrier")
        /// </summary>
        public IntentDetectionResult DetectIntent(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return new IntentDetectionResult 
                { 
                    Type = IntentType.None,
                    SuggestedTemplates = new List<string>()
                };
            }

            // Normaliser le message (minuscules, sans accents)
            var normalized = RemoveAccents(message.ToLower());

            // Vérifier si le mot "courrier" ou "lettre" est présent
            foreach (var keyword in _letterKeywords)
            {
                if (normalized.Contains(keyword))
                {
                    return new IntentDetectionResult
                    {
                        Type = IntentType.LetterRequest, // Type générique pour demande de courrier
                        Confidence = 1.0f,
                        MatchedKeywords = new List<string> { keyword },
                        ExplanationText = $"📝 Mot-clé détecté : '{keyword}'\n💡 Ouvrez le sélecteur de modèles pour choisir le type de courrier",
                        SuggestedTemplates = new List<string>() // Sera rempli par MainWindow avec TOUS les modèles
                    };
                }
            }

            return new IntentDetectionResult 
            { 
                Type = IntentType.None,
                SuggestedTemplates = new List<string>()
            };
        }


        /// <summary>
        /// Supprime les accents d'une chaîne
        /// </summary>
        private string RemoveAccents(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return text;

            var normalizedString = text.Normalize(NormalizationForm.FormD);
            var stringBuilder = new StringBuilder();

            foreach (var c in normalizedString)
            {
                var unicodeCategory = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c);
                if (unicodeCategory != System.Globalization.UnicodeCategory.NonSpacingMark)
                {
                    stringBuilder.Append(c);
                }
            }

            return stringBuilder.ToString().Normalize(NormalizationForm.FormC);
        }
    }
}
