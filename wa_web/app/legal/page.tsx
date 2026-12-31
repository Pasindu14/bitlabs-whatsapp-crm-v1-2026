import type { Metadata } from "next";
import Link from "next/link";
import { BrandMark } from "@/components/brand-mark";
import { PageHero } from "@/components/page-hero";
import { Button } from "@/components/ui/button";
import { PolicyContents } from "@/features/legal/components/policy-contents";
import { PolicyText } from "@/features/legal/components/policy-text";
import {
  POLICY_EFFECTIVE_DATE,
  POLICY_INTRO,
  POLICY_PARTS,
  POLICY_TITLE,
} from "@/features/legal/policy-content";

export const metadata: Metadata = {
  title: "Privacy, Terms and Refunds | Growchat",
  description: POLICY_TITLE,
};

/** Public page (no sign-in): allowed through in auth.config.ts. */
export default function LegalPage() {
  return (
    <div className="app-canvas min-h-svh">
      <header className="border-b bg-card">
        <div className="mx-auto flex max-w-6xl items-center justify-between gap-4 px-4 py-3 sm:px-6">
          <Link href="/sign-in" className="flex items-center gap-2.5">
            <BrandMark className="size-8" />
            <span className="text-[1.125rem] font-medium tracking-tight">Growchat</span>
          </Link>
          <Button asChild variant="outline" size="sm" className="rounded-full">
            <Link href="/sign-in">Open Growchat</Link>
          </Button>
        </div>
      </header>

      <div className="mx-auto max-w-6xl px-4 py-6 sm:px-6 sm:py-8">
        <PageHero title={POLICY_TITLE} description={`Effective date: ${POLICY_EFFECTIVE_DATE}`} />

        <div className="mt-6 grid items-start gap-6 lg:grid-cols-[17rem_minmax(0,1fr)]">
          <PolicyContents className="rounded-2xl border bg-card p-5 lg:sticky lg:top-6 lg:max-h-[calc(100svh-3rem)] lg:overflow-y-auto" />

          <main className="rounded-2xl border bg-card px-5 py-7 text-[15px] leading-relaxed text-foreground/80 sm:px-10 sm:py-10">
            <div className="max-w-[44rem] space-y-4">
              {POLICY_INTRO.map((text) => (
                <PolicyText key={text} block={{ type: "paragraph", text }} />
              ))}
            </div>

            {POLICY_PARTS.map((part) => (
              <section key={part.id} id={part.id} className="mt-12 max-w-[44rem] scroll-mt-6 border-t pt-10">
                <p className="text-[13px] text-muted-foreground">{part.label}</p>
                <h2 className="mt-1 text-[1.625rem] leading-tight font-normal tracking-[-0.02em] text-foreground">
                  {part.title}
                </h2>

                {part.sections.map((section) => (
                  <section key={section.number} id={`section-${section.number}`} className="mt-9 scroll-mt-6">
                    <h3 className="text-[1.125rem] leading-snug font-medium text-foreground">
                      {section.number}. {section.title}
                    </h3>
                    <div className="mt-3 space-y-3.5">
                      {section.blocks.map((block, i) => (
                        <PolicyText key={i} block={block} />
                      ))}
                    </div>
                  </section>
                ))}
              </section>
            ))}
          </main>
        </div>
      </div>
    </div>
  );
}
