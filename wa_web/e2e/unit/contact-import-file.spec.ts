import { test, expect } from "@playwright/test";
import ExcelJS from "exceljs";
import { rowsFromCells, rowsFromFile, rowsFromText, rowsToText } from "@/features/contacts/lib/contact-import-file";

test.describe("contact import parsing", () => {
  test("pasted lines without a header keep the old phone, name format", () => {
    expect(rowsFromText("971501234567\n971509876543, Jane Doe\n\n447700900123\tJohn")).toEqual([
      { phone: "971501234567", name: undefined },
      { phone: "971509876543", name: "Jane Doe" },
      { phone: "447700900123", name: "John" },
    ]);
  });

  test("the template's header row is skipped, not imported as a number", () => {
    expect(rowsFromText("﻿phone,name\n971501234567,Jane Doe")).toEqual([
      { phone: "971501234567", name: "Jane Doe" },
    ]);
  });

  test("header columns can be in any order and use other names", () => {
    expect(rowsFromCells([["Full Name", "Mobile No"], ["Kasun Perera", "94771234567"]])).toEqual([
      { phone: "94771234567", name: "Kasun Perera" },
    ]);
  });

  test("quoted names with commas and semicolon CSVs are read correctly", () => {
    expect(rowsFromText('phone,name\n971501234567,"Doe, Jane"')).toEqual([{ phone: "971501234567", name: "Doe, Jane" }]);
    expect(rowsFromText("phone;name\n971501234567;Jane")).toEqual([{ phone: "971501234567", name: "Jane" }]);
  });

  test("rows round-trip through the paste box", () => {
    const rows = [{ phone: "971501234567", name: "Doe, Jane" }, { phone: "94771234567", name: undefined }];
    expect(rowsFromText(rowsToText(rows))).toEqual(rows);
  });

  test("an .xlsx upload keeps every digit, whether the phone is text or a number", async () => {
    const wb = new ExcelJS.Workbook();
    const sheet = wb.addWorksheet("Contacts");
    sheet.columns = [
      { header: "phone", key: "phone", style: { numFmt: "@" } },
      { header: "name", key: "name" },
    ];
    sheet.addRow({ phone: "971501234567", name: "Jane Doe" });
    sheet.addRow({ phone: 94771234567, name: "Kasun" }); // typed into a General cell → stored as a number
    const file = new File([await wb.xlsx.writeBuffer()], "contacts.xlsx");

    expect(await rowsFromFile(file)).toEqual([
      { phone: "971501234567", name: "Jane Doe" },
      { phone: "94771234567", name: "Kasun" },
    ]);
  });

  test("an old .xls file gets a clear message", async () => {
    await expect(rowsFromFile(new File(["x"], "contacts.xls"))).rejects.toThrow(/\.xlsx or \.csv/);
  });
});
