using Microsoft.Extensions.AI;
using ModelContextProtocol.Server;
using System.ComponentModel;

namespace CommerceCore.API.MCP
{
    [McpServerPromptType]
    public sealed class ErpMcpPrompts
    {
        [McpServerPrompt(Name = "daily_executive_briefing")]
        [Description("Generates a 60-second morning Operations & Financial briefing for a business owner: combines stockout risks, supplier overcharges, and contract cross-checks into prioritized actions.")]
        public static ChatMessage DailyExecutiveBriefing(
                [Description("Low stock quantity threshold across branches (default 20)")] int stockThreshold = 20,
                [Description("Number of recent invoices to scan for overcharges (default 10)")] int invoiceLimit = 10,
                [Description("Briefing language: 'Arabic' or 'English'")] string language = "Arabic")
        {
            return new ChatMessage(
                ChatRole.User,
                $"""
            You are the Operations & Financial Advisor for this business. Prepare a sharp, 60-second Morning Executive Briefing in {language} so the owner knows exactly where money is leaking and what needs action TODAY.

            Follow these exact steps using the live ERP MCP tools (do NOT guess or invent any numbers):
            1. Call `get_recent_invoice_discrepancies` (limit={invoiceLimit}) to detect supplier overcharges and unagreed pricing.
            2. Call `get_low_stock_products` (threshold={stockThreshold}) to identify branches facing imminent stockouts.
            3. Call `get_supplier_price_agreements` (skuOrSupplierName="") to map low-stock SKUs to contracted suppliers, agreed unit prices, and payment terms.
            4. Cross-check: Flag any supplier who BOTH supplies a low-stock item AND has an active invoice overcharge—warn the owner before reordering!

            Format the briefing clearly for a busy owner (no generic filler):
            - **🔴 Top 3 Decisions Needed Today:** Ranked by financial/operational urgency.
            - **💸 Cash Leaks (Supplier Overcharges):** Total overcharge in the tenant's currency + a compact table (Invoice #, Supplier, SKU, Billed vs. Agreed Price, Overcharge).
            - **📦 Stockout Risk & Smart Reorder Plan:** Table of critical items (SKU, Branch, Current Stock vs. Reorder Level, Contracted Supplier, Agreed Unit Price, Risk Warning if that supplier has an overcharge).
            - **📩 Ready-to-Send Action Message:** One short, direct WhatsApp/email message to the supplier with the highest overcharge requesting a credit note before the next order.
            """);
        }
    }
}
