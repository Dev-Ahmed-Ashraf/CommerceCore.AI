using System.ClientModel;
using CommerceCore.Application.Common.Behaviors;
using CommerceCore.Application.DTOs;
using CommerceCore.Application.Interfaces.AI;
using CommerceCore.Domain.Enums;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace CommerceCore.Infrastructure.AI.Extraction
{
    public sealed class AiDocumentIntakeService(
    IChatClient chatClient,
    ILogger<AiDocumentIntakeService> logger) : IDocumentIntakeService
    {
        public async Task<ParsedOrderDraftDto> ParseOrderMessageAsync(
            string rawMessage,
            Guid tenantId,
            CancellationToken cancellationToken = default)
        {
            logger.LogInformation(
                "[AI Phase 1] Parsing unstructured order message for Tenant '{TenantId}' ({Length} chars).",
                tenantId,
                rawMessage.Length);

            var systemPrompt = """
            You are an expert order intake parser for Egyptian/MENA B2B distribution and E-Commerce companies.
            Extract structured order details from messy customer messages (Egyptian Arabic, Modern Standard Arabic, Franco-Arab, or English).

            STRICT RULES:
            1. If the customer changes their mind mid-message (e.g., "عايز 2 ... لا خليهم 4"), extract ONLY the final intended quantity.
            2. If an item is cancelled mid-message (e.g., "الغِي الشاحن"), do NOT include it in the items list.
            3. Extract the exact SKU ONLY if explicitly written in the message (e.g., SKU-1042-PRO, CT-SSD-2TB). NEVER invent or guess a SKU; return an empty string "" if not mentioned.
            4. If the customer name is not mentioned, return "Unknown Customer".
            5. If the message is NOT an order (e.g., just a greeting or general question), return an empty Items list.
            """;

            var messages = new List<ChatMessage>
        {
            new(ChatRole.System, systemPrompt),
            new(ChatRole.User, $"""
                Extract the order from the message delimited by triple backticks:
                ```
                {rawMessage}
                ```
                """)
        };

            var options = new ChatOptions
            {
                Temperature = 0.0f ,// صفر عشان نمنع الإبداع ونضمن أعلى ثبات في استخراج البيانات
                AdditionalProperties = new AdditionalPropertiesDictionary
                {
                    ["TenantId"] = tenantId,
                    ["FeatureName"] = "WhatsAppOrderParser"
                }
            };

            // السحر هنا: Microsoft.Extensions.AI بيحول AiParsedOrderSchema لـ JSON Schema ويجبر الموديل يلتزم بيه
            var response = await chatClient.GetResponseAsync<AiParsedOrderSchema>(
                messages,
                options,
                cancellationToken: cancellationToken);

            var parsed = response.Result
                ?? throw new InvalidOperationException("AI returned an empty structured response.");

            // Mapping آمن من الـ AI Schema إلى Application DTO
            var channel = Enum.TryParse<OrderChannel>(parsed.Channel, ignoreCase: true, out var parsedChannel)
                ? parsedChannel
                : OrderChannel.WhatsApp;

            var items = parsed.Items
                .Where(i => i.Quantity > 0) // حماية إضافية بـ C# ضد أي كمية صفر أو سالبة
                .Select(i => new ParsedOrderLineDraftDto(
                    i.Sku?.Trim() ?? string.Empty,
                    i.RawDescription.Trim(),
                    i.Quantity))
                .ToList();

            return new ParsedOrderDraftDto(
                IsStubResult: false, // البانر الأصفر في Angular المفروض يختفي دلوقتي!
                PhaseNotice: $"Parsed live via {response.ModelId} (In: {response.Usage?.InputTokenCount} / Out: {response.Usage?.OutputTokenCount} tokens)",
                CustomerName: parsed.CustomerName,
                DetectedLanguage: parsed.DetectedLanguage,
                Channel: channel,
                Items: items);
        }

        public async Task<ExtractedSupplierInvoiceDto> ExtractSupplierInvoiceAsync(
            Stream fileStream,
            string fileName,
            Guid tenantId,
            CancellationToken cancellationToken = default)
        {
            logger.LogInformation(
                "[AI Phase 1] Extracting supplier invoice '{FileName}' for Tenant '{TenantId}'.",
                fileName,
                tenantId);

            // 1. تحديد نوع الملف (MIME Type) وتحويل الـ Stream لـ byte[]
            var mimeType = GetMimeType(fileName);
            using var memoryStream = new MemoryStream();
            await fileStream.CopyToAsync(memoryStream, cancellationToken);
            var fileBytes = memoryStream.ToArray();

            if (fileBytes.Length == 0)
            {
                throw new DomainRuleException(
                    "Please attach a non-empty PDF, PNG, JPG, or WEBP supplier invoice file.",
                    400);
            }

            var systemPrompt = """
        You are a strict financial document extraction engine for B2B ERP and E-Commerce accounting.
        Extract supplier invoice data accurately from the attached image/document.

        STRICT RULES:
        1. Extract the exact SKU/Item Code as printed on the invoice. If no SKU is printed for a row, return "".
        2. Extract the exact Unit Price (price per single unit, NOT the line total) as a decimal number without currency symbols.
        3. Extract Quantity as an integer.
        4. Format InvoiceDate strictly as YYYY-MM-DD. If unclear or missing, return today's date.
        5. Currency should be a 3-letter ISO code (e.g., EGP, USD, SAR). Default to EGP if not specified.
        6. If the uploaded image is NOT an invoice or has no line items, return an empty Items list and set DetectedSupplierName to "Not an Invoice".
        """;

            // 2. تجهيز رسالة المستخدم:
            // Gemini's OpenAI-compatible endpoint rejects raw `application/pdf` file blocks with HTTP 400.
            // For PDFs, extract text via PdfPig (or fall back to embedded page images for scanned PDFs).
            // For raster images (PNG/JPG/WEBP), send binary DataContent directly as before.
            var userMessage = string.Equals(mimeType, "application/pdf", StringComparison.OrdinalIgnoreCase)
                ? BuildPdfUserMessage(fileBytes)
                : new ChatMessage(ChatRole.User,
                [
                    new TextContent("Extract the supplier invoice header and all line items from this attached document."),
                    new DataContent(fileBytes, mimeType)
                ]);

            var messages = new List<ChatMessage>
            {
                new(ChatRole.System, systemPrompt),
                userMessage
            };

            var options = new ChatOptions
            {
                Temperature = 0.0f, // صفر عشان الدقة المالية ومنع أي تخمين في الأرقام
                AdditionalProperties = new AdditionalPropertiesDictionary
                {
                    ["TenantId"] = tenantId,
                    ["FeatureName"] = "SupplierInvoiceVision",
                    ["BypassCache"] = true
                }
            };

            ChatResponse<AiExtractedInvoiceSchema> response;
            try
            {
                response = await chatClient.GetResponseAsync<AiExtractedInvoiceSchema>(
                    messages,
                    options,
                    cancellationToken: cancellationToken);
            }
            catch (ClientResultException ex)
            {
                var rawErrorBody = ex.GetRawResponse()?.Content?.ToString();
                var diagnosticDetail = string.IsNullOrWhiteSpace(rawErrorBody) ? ex.Message : rawErrorBody;

                logger.LogError(
                    ex,
                    "[AI Phase 1] Gemini invoice extraction failed with HTTP {Status} for Tenant '{TenantId}' ({FileName}). Provider response: {RawErrorBody}",
                    ex.Status,
                    tenantId,
                    fileName,
                    diagnosticDetail);

                throw new DomainRuleException(
                    $"AI invoice extraction failed (HTTP {ex.Status}): {diagnosticDetail}",
                    statusCode: 502);
            }

            var extracted = response.Result
                ?? throw new InvalidOperationException("AI returned an empty invoice extraction response.");

            // 3. Parsing آمن للتاريخ والأرقام بـ C#
            var invoiceDate = DateTime.TryParse(extracted.InvoiceDate, out var parsedDate)
                ? parsedDate.Date
                : DateTime.UtcNow.Date;

            var items = extracted.Items
                .Where(i => i.Quantity > 0 && i.UnitPrice >= 0)
                .Select(i => new ExtractedInvoiceLineDto(
                    i.Sku?.Trim() ?? string.Empty,
                    i.Description.Trim(),
                    i.Quantity,
                    i.UnitPrice))
                .ToList();

            return new ExtractedSupplierInvoiceDto(
                IsStubResult: false,
                PhaseNotice: $"Extracted live via {response.ModelId} (In: {response.Usage?.InputTokenCount} / Out: {response.Usage?.OutputTokenCount} tokens)",
                DetectedSupplierName: extracted.DetectedSupplierName.Trim(),
                InvoiceNumber: string.IsNullOrWhiteSpace(extracted.InvoiceNumber) ? "UNKNOWN" : extracted.InvoiceNumber.Trim(),
                InvoiceDate: invoiceDate,
                Currency: string.IsNullOrWhiteSpace(extracted.Currency) ? "EGP" : extracted.Currency.Trim().ToUpperInvariant(),
                Items: items);
        }

        private static ChatMessage BuildPdfUserMessage(byte[] fileBytes)
        {
            const int maxFallbackImages = 5;

            PdfDocument document;
            try
            {
                document = PdfDocument.Open(fileBytes);
            }
            catch (Exception ex) when (ex is not DomainRuleException)
            {
                throw new DomainRuleException(
                    "The uploaded file is not a valid readable PDF document. Please upload a valid PDF or an image (PNG/JPG/WEBP).",
                    400);
            }

            using (document)
            {
                var sb = new StringBuilder();
                var imageContents = new List<AIContent>();

                foreach (var page in document.GetPages())
                {
                    var pageText = ContentOrderTextExtractor.GetText(page);
                    if (string.IsNullOrWhiteSpace(pageText))
                    {
                        pageText = page.Text;
                    }

                    if (!string.IsNullOrWhiteSpace(pageText))
                    {
                        if (sb.Length > 0)
                        {
                            sb.Append("\n\n");
                        }

                        sb.Append(pageText);
                    }
                }

                var extractedText = sb.ToString();
                if (!string.IsNullOrWhiteSpace(extractedText))
                {
                    return new ChatMessage(ChatRole.User,
                    [
                        new TextContent($"Extract the supplier invoice header and all line items from the following PDF invoice text:\n```\n{extractedText}\n```")
                    ]);
                }

                // Scanned/image-only PDF fallback: extract embedded images (up to 5) as PNG/JPEG DataContent
                foreach (var page in document.GetPages())
                {
                    foreach (var image in page.GetImages())
                    {
                        if (imageContents.Count >= maxFallbackImages)
                        {
                            break;
                        }

                        if (image.TryGetPng(out var pngBytes) && pngBytes is { Length: > 0 })
                        {
                            imageContents.Add(new DataContent(pngBytes, "image/png"));
                        }
                        else if (image.RawBytes.Length >= 2 &&
                                 image.RawBytes[0] == 0xFF &&
                                 image.RawBytes[1] == 0xD8)
                        {
                            imageContents.Add(new DataContent(image.RawBytes.ToArray(), "image/jpeg"));
                        }
                    }

                    if (imageContents.Count >= maxFallbackImages)
                    {
                        break;
                    }
                }

                if (imageContents.Count > 0)
                {
                    List<AIContent> contents =
                    [
                        new TextContent("Extract the supplier invoice header and all line items from these scanned invoice page image(s)."),
                        .. imageContents
                    ];
                    return new ChatMessage(ChatRole.User, contents);
                }
            }

            throw new DomainRuleException(
                "The uploaded PDF contains no extractable text or embedded images. Please upload a digital PDF or a PNG/JPG/WEBP image of the invoice.",
                400);
        }

        private static string GetMimeType(string fileName)
        {
            var ext = Path.GetExtension(fileName).ToLowerInvariant();
            return ext switch
            {
                ".png" => "image/png",
                ".jpg" or ".jpeg" => "image/jpeg",
                ".webp" => "image/webp",
                ".pdf" => "application/pdf",
                _ => throw new DomainRuleException($"Unsupported file type '{ext}'. Upload PNG, JPG, WEBP, or PDF.", 400)
            };
        }


        // =========================================================================
        // AI-Only Schema DTOs (مخصصة للـ JSON Schema ومزودة بـ Descriptions للموديل)
        // =========================================================================
        private sealed class AiParsedOrderSchema
        {
            [Description("Customer or company name if mentioned in the message, otherwise 'Unknown Customer'.")]
            public string CustomerName { get; set; } = "Unknown Customer";

            [Description("Detected language(s), e.g., 'Egyptian Arabic', 'English', 'Franco-Arab', or 'Arabic + English'.")]
            public string DetectedLanguage { get; set; } = "Unknown";

            [Description("Must be one of: WhatsApp, Web, B2BPortal. Default to WhatsApp for chat-style messages.")]
            public string Channel { get; set; } = "WhatsApp";

            [Description("Final list of requested products after applying any edits or cancellations in the message.")]
            public List<AiParsedOrderLineSchema> Items { get; set; } = [];
        }

        private sealed class AiParsedOrderLineSchema
        {
            [Description("Exact product SKU code ONLY if explicitly written in the message (e.g., SKU-1042-PRO). Empty string if not mentioned.")]
            public string Sku { get; set; } = string.Empty;

            [Description("Clean product name or description as requested by the customer.")]
            public string RawDescription { get; set; } = string.Empty;

            [Description("Final integer quantity requested (must be > 0).")]
            public int Quantity { get; set; }
        }

        private sealed class AiExtractedInvoiceSchema
        {
            [Description("Supplier or vendor company name printed at the top of the invoice.")]
            public string DetectedSupplierName { get; set; } = "Unknown Supplier";

            [Description("Invoice number/reference code as printed on the document.")]
            public string InvoiceNumber { get; set; } = string.Empty;

            [Description("Invoice date formatted strictly as YYYY-MM-DD.")]
            public string InvoiceDate { get; set; } = string.Empty;

            [Description("3-letter currency code such as EGP, USD, or SAR.")]
            public string Currency { get; set; } = "EGP";

            [Description("All product line items listed in the invoice table.")]
            public List<AiExtractedInvoiceLineSchema> Items { get; set; } = [];
        }

        private sealed class AiExtractedInvoiceLineSchema
        {
            [Description("Exact product SKU/code printed in the row, or empty string if absent.")]
            public string Sku { get; set; } = string.Empty;

            [Description("Product name or description as printed on the invoice.")]
            public string Description { get; set; } = string.Empty;

            [Description("Quantity billed as an integer.")]
            public int Quantity { get; set; }

            [Description("Unit price for a single item (NOT the row total) as a decimal number.")]
            public decimal UnitPrice { get; set; }
        }
    }
}
