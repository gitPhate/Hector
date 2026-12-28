using System.Collections.Generic;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Actions;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Outline.Destinations;
using UglyToad.PdfPig.Tokenization.Scanner;
using UglyToad.PdfPig.Tokens;
using UglyToad.PdfPig.Writer;

namespace Hector.PDF
{
    internal static class PDFPageCopier
    {
        // Appends every page of the source document, annotations included.
        // The source document is altered in memory, so it cannot be used for anything else afterwards.
        public static void AddAllPages(PdfDocumentBuilder outputDocument, PdfDocument sourceDocument)
        {
            EmptyPageObjects(sourceDocument);

            int pageOffset = outputDocument.Pages.Count;
            PdfDocumentBuilder.AddPageOptions pageOptions = new()
            {
                KeepAnnotations = true,
                CopyLinkFunc = action => CopyLink(action, pageOffset, sourceDocument.NumberOfPages)
            };

            for (int pageNumber = 1; pageNumber <= sourceDocument.NumberOfPages; pageNumber++)
            {
                outputDocument.AddPage(sourceDocument, pageNumber, pageOptions);
            }
        }

        // Before rewriting a link, PdfPig copies everything it refers to. A link to a page would drag that page along,
        // then the pages it links to, recursing until the stack overflows. PdfPig has already read the page tree it
        // copies pages from, so the page objects the links refer to can be emptied.
        private static void EmptyPageObjects(PdfDocument document)
        {
            IPdfTokenScanner scanner = document.Structure.TokenScanner;
            HashSet<IndirectReference> visited = [];
            Stack<IToken> pending = new();
            pending.Push(document.Structure.Catalog.CatalogDictionary.Data[NameToken.Pages.Data]);

            while (pending.TryPop(out IToken? token))
            {
                if (token is not IndirectReferenceToken reference
                    || !visited.Add(reference.Data)
                    || scanner.Get(reference.Data)?.Data is not DictionaryToken node)
                {
                    continue;
                }

                if (!node.TryGet(NameToken.Kids, out IToken kidsToken))
                {
                    scanner.ReplaceToken(reference.Data, NullToken.Instance);
                    continue;
                }

                IToken? kids = kidsToken is IndirectReferenceToken kidsReference ? scanner.Get(kidsReference.Data)?.Data : kidsToken;
                if (kids is ArrayToken kidsArray)
                {
                    foreach (IToken kid in kidsArray.Data)
                    {
                        pending.Push(kid);
                    }
                }
            }
        }

        // Only a GoTo action points into the source document, and PdfPig drops its link unless it gets a new action back.
        // Returning any other action as it is makes PdfPig copy URI, GoToR and Launch links unchanged.
        private static PdfAction? CopyLink(PdfAction action, int pageOffset, int sourcePageCount)
        {
            if (action is not GoToAction goTo)
            {
                return action;
            }

            ExplicitDestination destination = goTo.Destination;
            if (destination.PageNumber < 1 || destination.PageNumber > sourcePageCount)
            {
                return null;
            }

            return new GoToAction(new ExplicitDestination(pageOffset + destination.PageNumber, destination.Type, destination.Coordinates));
        }
    }
}
