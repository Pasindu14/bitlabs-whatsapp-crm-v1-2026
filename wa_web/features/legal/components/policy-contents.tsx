import { POLICY_PARTS } from "@/features/legal/policy-content";
import { cn } from "@/lib/utils";

/** Table of contents. Phones get the four parts only; wider screens also list every section. */
export function PolicyContents({ className }: { className?: string }) {
  return (
    <nav aria-label="On this page" className={cn("text-[13.5px]", className)}>
      <p className="mb-3 font-medium">On this page</p>
      <ol className="space-y-3 lg:space-y-5">
        {POLICY_PARTS.map((part) => (
          <li key={part.id}>
            <a href={`#${part.id}`} className="block leading-snug font-medium text-foreground hover:text-primary">
              <span className="block text-[12px] font-normal text-muted-foreground">{part.label}</span>
              {part.title}
            </a>
            <ol className="mt-2 hidden space-y-1.5 border-l pl-3 lg:block">
              {part.sections.map((section) => (
                <li key={section.number}>
                  <a
                    href={`#section-${section.number}`}
                    className="block leading-snug text-muted-foreground hover:text-foreground"
                  >
                    {section.number}. {section.title}
                  </a>
                </li>
              ))}
            </ol>
          </li>
        ))}
      </ol>
    </nav>
  );
}
