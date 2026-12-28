using System;
using System.Collections.Generic;
using System.Linq;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Tokenization.Scanner;
using UglyToad.PdfPig.Tokens;

namespace Hector.PDF
{
    // PdfPig does not copy the layer settings (/OCProperties) of a document, so every layer is visible in the output.
    // Hector rejects a document whose layers hide something rather than reveal it.
    internal static class PDFLayerGuard
    {
        private static readonly NameToken OptionalContentProperties = NameToken.Create("OCProperties");
        private static readonly NameToken DefaultConfiguration = NameToken.Create("D");

        public static void EnsureNoHiddenLayers(PdfDocument document)
        {
            IPdfTokenScanner scanner = document.Structure.TokenScanner;
            DictionaryToken catalog = document.Structure.Catalog.CatalogDictionary;

            if (Get(scanner, catalog, OptionalContentProperties) is DictionaryToken properties
                && (ConfigurationHidesLayers(scanner, properties) || HasContentShownOnlyWhileALayerIsOff(scanner, catalog)))
            {
                throw new NotSupportedException("The PDF has layers hidden by default, which cannot be kept hidden in the output.");
            }
        }

        private static bool ConfigurationHidesLayers(IPdfTokenScanner scanner, DictionaryToken properties)
        {
            if (Get(scanner, properties, DefaultConfiguration) is not DictionaryToken configuration)
            {
                return false;
            }

            if (Items(scanner, configuration, "OFF").Length > 0)
            {
                return true;
            }

            if (Get(scanner, configuration, NameToken.Create("BaseState")) is NameToken { Data: "OFF" }
                && Items(scanner, properties, "OCGs").Except(Items(scanner, configuration, "ON")).Any())
            {
                return true;
            }

            // /AS lets the viewer switch layers off by itself, following the usage each layer declares.
            return Items(scanner, configuration, "AS")
                .Select(x => Resolve(scanner, x))
                .OfType<DictionaryToken>()
                .Where(x => Get(scanner, x, NameToken.Create("Event")) is NameToken { Data: "View" })
                .SelectMany(x => Items(scanner, x, "OCGs"))
                .Any(x => IsOffWhenViewed(scanner, x));
        }

        private static bool IsOffWhenViewed(IPdfTokenScanner scanner, IToken layer)
        {
            return Resolve(scanner, layer) is DictionaryToken dictionary
                && Get(scanner, dictionary, NameToken.Create("Usage")) is DictionaryToken usage
                && Get(scanner, usage, NameToken.Create("View")) is DictionaryToken view
                && Get(scanner, view, NameToken.Create("ViewState")) is NameToken { Data: "OFF" };
        }

        // A membership dictionary (/OCMD) can show content only while a layer is off, so it is hidden with all layers on.
        // They can sit anywhere a page refers to: resources, forms, annotations.
        private static bool HasContentShownOnlyWhileALayerIsOff(IPdfTokenScanner scanner, DictionaryToken catalog)
        {
            HashSet<IndirectReference> visited = [];
            Stack<IToken> pending = new();
            pending.Push(catalog.Data[NameToken.Pages.Data]);

            while (pending.TryPop(out IToken? token))
            {
                switch (token)
                {
                    case IndirectReferenceToken reference when visited.Add(reference.Data):
                        if (scanner.Get(reference.Data)?.Data is IToken target)
                        {
                            pending.Push(target);
                        }
                        break;
                    case StreamToken stream:
                        pending.Push(stream.StreamDictionary);
                        break;
                    case ArrayToken array:
                        foreach (IToken item in array.Data)
                        {
                            pending.Push(item);
                        }
                        break;
                    case DictionaryToken dictionary:
                        if (IsShownOnlyWhileALayerIsOff(scanner, dictionary))
                        {
                            return true;
                        }
                        foreach (IToken value in dictionary.Data.Values)
                        {
                            pending.Push(value);
                        }
                        break;
                }
            }

            return false;
        }

        private static bool IsShownOnlyWhileALayerIsOff(IPdfTokenScanner scanner, DictionaryToken dictionary)
        {
            if (Get(scanner, dictionary, NameToken.Type) is not NameToken { Data: "OCMD" })
            {
                return false;
            }

            return Get(scanner, dictionary, NameToken.Create("P")) is NameToken { Data: "AllOff" or "AnyOff" }
                || Negates(scanner, Get(scanner, dictionary, NameToken.Create("VE")));
        }

        // A visibility expression is a tree of arrays such as [/And layer [/Not layer]].
        private static bool Negates(IPdfTokenScanner scanner, IToken? expression)
        {
            return expression switch
            {
                NameToken name => name.Data == "Not",
                ArrayToken array => array.Data.Any(x => Negates(scanner, Resolve(scanner, x))),
                _ => false,
            };
        }

        private static IToken? Resolve(IPdfTokenScanner scanner, IToken token)
        {
            return token is IndirectReferenceToken reference ? scanner.Get(reference.Data)?.Data : token;
        }

        private static IToken? Get(IPdfTokenScanner scanner, DictionaryToken dictionary, NameToken key)
        {
            return dictionary.TryGet(key, out IToken token) ? Resolve(scanner, token) : null;
        }

        // The entries of an array, left unresolved so that layers compare by their reference.
        private static IToken[] Items(IPdfTokenScanner scanner, DictionaryToken dictionary, string key)
        {
            return Get(scanner, dictionary, NameToken.Create(key)) is ArrayToken array ? array.Data.ToArray() : [];
        }
    }
}
