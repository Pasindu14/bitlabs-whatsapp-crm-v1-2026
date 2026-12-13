"use client";

import type { ColumnDef } from "@tanstack/react-table";
import { FileText, GalleryHorizontal, MoreHorizontal, RefreshCw } from "lucide-react";
import { Button } from "@/components/ui/button";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { DataTableColumnHeader } from "@/components/data-table/column-header";
import { TemplateStatusBadge } from "./template-status-badge";
import type { TemplateRow } from "@/features/templates/types";
import { rejectionText } from "@/features/templates/rejection-reason";

const dateTimeFmt = new Intl.DateTimeFormat(undefined, {
  month: "short",
  day: "numeric",
  year: "numeric",
  hour: "numeric",
  minute: "2-digit",
});

export interface TemplateColumnActions {
  onOpen: (id: string) => void;
  openSubmit: (id: string, name: string) => void;
  openDelete: (id: string, name: string) => void;
  onRefresh: (id: string) => void;
}

export function getTemplateColumns(actions: TemplateColumnActions): ColumnDef<TemplateRow>[] {
  const { onOpen, openSubmit, openDelete, onRefresh } = actions;

  return [
    {
      accessorKey: "name",
      header: ({ column }) => <DataTableColumnHeader column={column} title="Template" />,
      cell: ({ row }) => {
        const t = row.original;
        return (
          <Button
            type="button"
            variant="ghost"
            onClick={() => onOpen(t.id)}
            className="flex h-auto items-center justify-start gap-3 p-0 text-left text-sm font-normal whitespace-normal hover:bg-transparent active:translate-y-0"
          >
            <div className="flex h-9 w-9 items-center justify-center rounded-full bg-muted text-muted-foreground">
              <FileText className="h-4 w-4" />
            </div>
            <div className="min-w-0">
              <div className="truncate font-medium">{t.name}</div>
              <div className="flex items-center gap-1.5">
                <span className="truncate text-xs text-muted-foreground uppercase">{t.language}</span>
                {t.category === "Utility" && (
                  <span className="inline-flex shrink-0 items-center rounded-full bg-emerald-500/15 px-1.5 py-0.5 text-[10px] font-medium text-emerald-600 dark:text-emerald-400">
                    Utility
                  </span>
                )}
                {t.isCarousel && (
                  <span className="inline-flex shrink-0 items-center gap-1 rounded-full bg-sky-500/15 px-1.5 py-0.5 text-[10px] font-medium text-sky-600 dark:text-sky-400">
                    <GalleryHorizontal className="h-3 w-3" />
                    Carousel
                  </span>
                )}
              </div>
            </div>
          </Button>
        );
      },
      size: 300,
    },
    {
      accessorKey: "status",
      header: ({ column }) => <DataTableColumnHeader column={column} title="Status" />,
      cell: ({ row }) => {
        const t = row.original;
        return (
          <div className="flex flex-col items-start gap-1">
            <TemplateStatusBadge status={t.status} />
            {t.status === "Rejected" && rejectionText(t.rejectionReason) && (
              <span
                className="max-w-[260px] line-clamp-2 text-xs text-red-600 dark:text-red-400"
                title={rejectionText(t.rejectionReason) ?? undefined}
              >
                {rejectionText(t.rejectionReason)}
              </span>
            )}
          </div>
        );
      },
      size: 220,
    },
    {
      accessorKey: "createdAt",
      header: ({ column }) => <DataTableColumnHeader column={column} title="Created" />,
      cell: ({ row }) => (
        <span className="text-muted-foreground">{dateTimeFmt.format(new Date(row.original.createdAt))}</span>
      ),
      size: 170,
    },
    {
      accessorKey: "approvedAt",
      header: ({ column }) => <DataTableColumnHeader column={column} title="Approved" />,
      enableSorting: false,
      cell: ({ row }) => {
        const approvedAt = row.original.approvedAt;
        return (
          <span className="text-muted-foreground">
            {approvedAt ? dateTimeFmt.format(new Date(approvedAt)) : "—"}
          </span>
        );
      },
      size: 170,
    },
    {
      id: "actions",
      header: "Actions",
      enableSorting: false,
      enableHiding: false,
      cell: ({ row }) => {
        const t = row.original;
        const isDraft = t.status === "Draft";
        const isSubmitted = !!t.metaTemplateId;
        return (
          <DropdownMenu>
            <DropdownMenuTrigger asChild>
              <Button variant="ghost" size="icon" className="h-8 w-8">
                <MoreHorizontal className="h-4 w-4" />
                <span className="sr-only">Open actions</span>
              </Button>
            </DropdownMenuTrigger>
            <DropdownMenuContent align="end" className="w-48">
              <DropdownMenuItem onClick={() => onOpen(t.id)}>
                {isDraft ? "Edit" : "View"}
              </DropdownMenuItem>
              {isDraft && (
                <DropdownMenuItem onClick={() => openSubmit(t.id, t.name)}>
                  Submit for approval
                </DropdownMenuItem>
              )}
              {isSubmitted && (
                <DropdownMenuItem onClick={() => onRefresh(t.id)}>
                  <RefreshCw className="mr-2 h-4 w-4" />
                  Refresh status
                </DropdownMenuItem>
              )}
              <DropdownMenuSeparator />
              <DropdownMenuItem variant="destructive" onClick={() => openDelete(t.id, t.name)}>
                Delete
              </DropdownMenuItem>
            </DropdownMenuContent>
          </DropdownMenu>
        );
      },
      size: 80,
    },
  ];
}
