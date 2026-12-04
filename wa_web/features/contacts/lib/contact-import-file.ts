import type { ImportContactRow } from "@/features/contacts/types";

/** Column headers of the downloadable template. The parser also accepts common synonyms (see below). */
export const TEMPLATE_HEADERS = ["phone", "name"] as const;

const TEMPLATE_EXAMPLES: [string, string][] = [
  ["971501234567", "Jane Doe"],
  ["94771234567", "Kasun Perera"],
];

const PHONE_HEADER = /phone|mobile|number|whatsapp|tel|contact/i;
const NAME_HEADER = /name/i;

/** A real data row always has digits in its phone cell; a header row ("phone", "Mobile No") has none. */
const looksLikeHeader = (cells: string[]) => cells.length > 0 && !/\d/.test(cells[0] ?? "");

/**
 * Turns a grid of cells (from pasted text, a CSV or an Excel sheet) into import rows. An optional first header
 * row decides which column is the phone and which the name, so columns can be in any order. Without a header
 * the first column is the phone and the rest is the name.
 */
export function rowsFromCells(grid: string[][]): ImportContactRow[] {
  const cleaned = grid.map((r) => r.map((c) => c.trim())).filter((r) => r.some(Boolean));
  if (cleaned.length === 0) return [];

  let phoneIdx = 0;
  let nameIdx: number | null = null;
  let body = cleaned;

  if (looksLikeHeader(cleaned[0])) {
    const header = cleaned[0];
    const p = header.findIndex((h) => PHONE_HEADER.test(h));
    const n = header.findIndex((h, i) => i !== p && NAME_HEADER.test(h));
    phoneIdx = p >= 0 ? p : 0;
    nameIdx = n >= 0 ? n : null;
    body = cleaned.slice(1);
  }

  return body
    .map((cells) => {
      const phone = (cells[phoneIdx] ?? "").trim();
      const name =
        nameIdx !== null
          ? (cells[nameIdx] ?? "").trim()
          : cells.filter((_, i) => i !== phoneIdx).join(", ").trim();
      return { phone, name: name || undefined };
    })
    .filter((r) => r.phone.length > 0);
}

/** Splits one line on its delimiter (tab, semicolon for some Excel locales, else comma), honouring quotes. */
function splitLine(line: string): string[] {
  const delimiter = line.includes("\t") ? "\t" : line.includes(";") && !line.includes(",") ? ";" : ",";
  const cells: string[] = [];
  let cell = "";
  let quoted = false;
  for (let i = 0; i < line.length; i++) {
    const ch = line[i];
    if (ch === '"') {
      if (quoted && line[i + 1] === '"') {
        cell += '"';
        i++;
      } else {
        quoted = !quoted;
      }
    } else if (ch === delimiter && !quoted) {
      cells.push(cell);
      cell = "";
    } else {
      cell += ch;
    }
  }
  cells.push(cell);
  return cells;
}

/** Pasted text or CSV file contents → import rows. */
export function rowsFromText(text: string): ImportContactRow[] {
  const lines = text.replace(/^﻿/, "").split(/\r?\n/).filter((l) => l.trim());
  return rowsFromCells(lines.map(splitLine));
}

/** Rows → the "phone, name" lines shown in the paste box, so an uploaded file can be reviewed before import. */
export function rowsToText(rows: ImportContactRow[]): string {
  return rows.map((r) => (r.name ? `${r.phone}, ${r.name}` : r.phone)).join("\n");
}

/** Reads an uploaded .xlsx, .csv or .txt file into import rows. Only the first sheet of a workbook is read. */
export async function rowsFromFile(file: File): Promise<ImportContactRow[]> {
  if (/\.xlsx$/i.test(file.name)) {
    const ExcelJS = (await import("exceljs")).default;
    const workbook = new ExcelJS.Workbook();
    await workbook.xlsx.load(await file.arrayBuffer());
    const sheet = workbook.worksheets[0];
    if (!sheet) return [];
    const grid: string[][] = [];
    sheet.eachRow({ includeEmpty: false }, (row) => {
      const cells: string[] = [];
      // cell.text renders numbers in full (971501234567, not 9.7E+11), so a phone typed as a number survives.
      for (let c = 1; c <= row.cellCount; c++) cells.push(row.getCell(c).text ?? "");
      grid.push(cells);
    });
    return rowsFromCells(grid);
  }
  if (/\.xls$/i.test(file.name))
    throw new Error("Old .xls files aren't supported. Save it as .xlsx or .csv and upload again.");
  return rowsFromText(await file.text());
}

/**
 * Downloads contacts-template.xlsx: the two headers, two example rows, and the phone column formatted as Text
 * so Excel keeps every digit instead of showing 9.71502E+11.
 */
export async function downloadContactTemplate(): Promise<void> {
  const ExcelJS = (await import("exceljs")).default;
  const workbook = new ExcelJS.Workbook();
  const sheet = workbook.addWorksheet("Contacts");
  sheet.columns = [
    { header: TEMPLATE_HEADERS[0], key: "phone", width: 22, style: { numFmt: "@" } },
    { header: TEMPLATE_HEADERS[1], key: "name", width: 28 },
  ];
  sheet.getRow(1).font = { bold: true };
  for (const [phone, name] of TEMPLATE_EXAMPLES) sheet.addRow({ phone, name });

  const buffer = await workbook.xlsx.writeBuffer();
  const blob = new Blob([buffer], { type: "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" });
  const url = URL.createObjectURL(blob);
  const link = document.createElement("a");
  link.href = url;
  link.download = "contacts-template.xlsx";
  link.click();
  URL.revokeObjectURL(url);
}
