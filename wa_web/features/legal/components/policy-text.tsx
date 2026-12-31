import { Fragment } from "react";
import type { PolicyBlock } from "@/features/legal/policy-content";

const LINK_CLASS = "font-medium text-primary underline-offset-4 hover:underline break-words dark:text-[#6fd39a]";

/** Splits out email addresses, web addresses and international phone numbers so they can be tapped. */
const LINKABLE = /(https?:\/\/[^\s]+|[\w.+-]+@[\w-]+(?:\.[\w-]+)+|\+\d[\d ]{7,}\d)/g;

function hrefFor(token: string): string {
  if (token.startsWith("http")) return token;
  if (token.startsWith("+")) return `tel:${token.replace(/\s/g, "")}`;
  return `mailto:${token}`;
}

function LinkedText({ text }: { text: string }) {
  // split() with one capture group puts the matches at the odd positions.
  return text.split(LINKABLE).map((token, i) =>
    i % 2 === 1 ? (
      <a key={i} href={hrefFor(token)} className={LINK_CLASS}>
        {token}
      </a>
    ) : (
      <Fragment key={i}>{token}</Fragment>
    ),
  );
}

/** Renders one block of the policy: a paragraph, a small subheading or a bullet list. */
export function PolicyText({ block }: { block: PolicyBlock }) {
  switch (block.type) {
    case "subheading":
      return <h4 className="pt-1 text-[15px] font-medium text-foreground">{block.text}</h4>;
    case "list":
      return (
        <ul className="list-disc space-y-2 pl-5 marker:text-primary/60">
          {block.items.map((item) => (
            <li key={item} className="pl-1">
              <LinkedText text={item} />
            </li>
          ))}
        </ul>
      );
    case "paragraph":
      return (
        <p>
          <LinkedText text={block.text} />
        </p>
      );
  }
}
