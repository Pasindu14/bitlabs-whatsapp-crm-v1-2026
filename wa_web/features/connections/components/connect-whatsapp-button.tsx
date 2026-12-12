"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import Script from "next/script";
import { useRouter } from "next/navigation";
import { useQueryClient } from "@tanstack/react-query";
import { MessageCirclePlus } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Spinner } from "@/components/ui/spinner";
import { queryKeys } from "@/lib/hooks/query-keys";
import { completeEmbeddedSignupAction } from "@/features/connections/actions/connections-actions";
import {
  parseEmbeddedSignupMessage,
  type EmbeddedSignupSession,
} from "@/features/connections/lib/embedded-signup";

// Minimal typing of the parts of Meta's JS SDK we call.
interface FbLoginResponse {
  authResponse?: { code?: string } | null;
  status?: string;
}
interface FbSdk {
  init(params: { appId: string; autoLogAppEvents: boolean; xfbml: boolean; version: string }): void;
  login(callback: (response: FbLoginResponse) => void, options: Record<string, unknown>): void;
}
declare global {
  interface Window {
    FB?: FbSdk;
  }
}

const SDK_URL = "https://connect.facebook.net/en_US/sdk.js";
// Meta sends the asset ids (message event) and the code (login callback) separately; give the second one
// this long to arrive before calling the attempt failed.
const PAIRING_TIMEOUT_MS = 15_000;

let initializedFor: string | null = null;

function initSdk(appId: string, version: string) {
  if (!window.FB || initializedFor === appId) return;
  window.FB.init({ appId, autoLogAppEvents: true, xfbml: true, version });
  initializedFor = appId;
}

type Phase = "idle" | "popup" | "saving";

interface Props {
  appId: string;
  configId: string;
  graphApiVersion: string;
  /** SuperAdmin onboarding on a company's behalf. Omit for a CompanyAdmin (the API uses their own company). */
  companyId?: string;
  label?: string;
  /** e.g. a SuperAdmin hasn't picked the company yet. */
  disabled?: boolean;
}

/**
 * Self-serve WhatsApp onboarding (Meta Embedded Signup, PRD 4.2b). Opens Meta's popup; the business picks or
 * creates its WhatsApp account and number (or keeps its WhatsApp Business app number: coexistence), and the
 * API finishes the setup. No credentials are typed or seen by anyone.
 */
export function ConnectWhatsAppButton({ appId, configId, graphApiVersion, companyId, label, disabled = false }: Props) {
  const router = useRouter();
  const queryClient = useQueryClient();
  const [phase, setPhase] = useState<Phase>("idle");
  const [sdkReady, setSdkReady] = useState(false);

  const codeRef = useRef<string | null>(null);
  const sessionRef = useRef<EmbeddedSignupSession | null>(null);
  const submittedRef = useRef(false);
  const timeoutRef = useRef<ReturnType<typeof setTimeout> | null>(null);

  const reset = useCallback(() => {
    codeRef.current = null;
    sessionRef.current = null;
    submittedRef.current = false;
    if (timeoutRef.current) clearTimeout(timeoutRef.current);
    timeoutRef.current = null;
    setPhase("idle");
  }, []);

  /** Runs once both halves (code + asset ids) are in. */
  const tryComplete = useCallback(async () => {
    const code = codeRef.current;
    const session = sessionRef.current;
    if (!code || !session || submittedRef.current) return;
    submittedRef.current = true;
    if (timeoutRef.current) clearTimeout(timeoutRef.current);
    setPhase("saving");

    const res = await completeEmbeddedSignupAction({
      code,
      wabaId: session.wabaId,
      phoneNumberId: session.phoneNumberId,
      businessId: session.businessId,
      isCoexistence: session.isCoexistence,
      ...(companyId ? { companyId } : {}),
    });

    if (res.success) {
      toast.success(`${res.data.displayPhoneNumber || "Your number"} is connected`, {
        description: session.isCoexistence
          ? "You can keep using the WhatsApp Business app. We're importing your contacts and recent chats."
          : "If you haven't yet, add a payment method in WhatsApp Manager so Meta can bill your conversations.",
        duration: 10_000,
      });
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: queryKeys.connections.all }),
        queryClient.invalidateQueries({ queryKey: queryKeys.wabaConnections.all }),
      ]);
      router.refresh();
    } else {
      toast.error("WhatsApp couldn't be connected", { description: res.error, duration: 10_000 });
    }
    reset();
  }, [companyId, queryClient, reset, router]);

  // Meta posts the chosen WABA / phone number ids (or a cancel / error) to this window.
  useEffect(() => {
    function onMessage(event: MessageEvent) {
      const parsed = parseEmbeddedSignupMessage(event.origin, event.data);
      if (!parsed) return;

      if (parsed.kind === "finish") {
        sessionRef.current = parsed.session;
        void tryComplete();
      } else if (parsed.kind === "cancel") {
        toast.info("WhatsApp setup was closed", {
          description: parsed.step ? `It stopped at: ${parsed.step.replaceAll("_", " ").toLowerCase()}.` : undefined,
        });
        reset();
      } else {
        toast.error("Meta reported a problem during setup", {
          description: [parsed.message, parsed.sessionId && `Reference: ${parsed.sessionId}`]
            .filter(Boolean)
            .join(" · "),
          duration: 15_000,
        });
        reset();
      }
    }
    window.addEventListener("message", onMessage);
    return () => window.removeEventListener("message", onMessage);
  }, [reset, tryComplete]);

  useEffect(() => () => {
    if (timeoutRef.current) clearTimeout(timeoutRef.current);
  }, []);

  function launch() {
    if (!window.FB) {
      toast.error("Meta's sign-in didn't load. Check that nothing is blocking facebook.com and try again.");
      return;
    }
    reset();
    setPhase("popup");

    // Must be a plain (non-async) callback: Meta's SDK rejects async functions here.
    window.FB.login(
      (response) => {
        const code = response.authResponse?.code;
        if (!code) {
          // Closed without finishing. A cancel message usually explains more; this is the fallback.
          if (!submittedRef.current) setPhase("idle");
          return;
        }
        codeRef.current = code;
        if (sessionRef.current) {
          void tryComplete();
        } else {
          timeoutRef.current = setTimeout(() => {
            if (submittedRef.current) return;
            toast.error("Meta didn't send the WhatsApp account details. Please try again.");
            reset();
          }, PAIRING_TIMEOUT_MS);
        }
      },
      {
        config_id: configId,
        response_type: "code",
        override_default_response_type: true,
        extras: {
          setup: {},
          // Lets a business keep its WhatsApp Business app number (coexistence) as one of the choices.
          featureType: "whatsapp_business_app_onboarding",
          sessionInfoVersion: "3",
        },
      }
    );
  }

  const busy = phase !== "idle";

  return (
    <>
      <Script
        src={SDK_URL}
        strategy="lazyOnload"
        crossOrigin="anonymous"
        // onReady (not onLoad) also fires on re-mount, when the SDK is already on the page after navigation.
        onReady={() => {
          initSdk(appId, graphApiVersion);
          setSdkReady(true);
        }}
      />
      <Button onClick={launch} disabled={disabled || busy || !sdkReady}>
        {busy ? <Spinner data-icon="inline-start" /> : <MessageCirclePlus data-icon="inline-start" />}
        {phase === "saving" ? "Connecting…" : phase === "popup" ? "Finish in the Meta window…" : (label ?? "Connect WhatsApp")}
      </Button>
    </>
  );
}
