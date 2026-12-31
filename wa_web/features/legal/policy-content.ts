/**
 * Wording of the public policy page, copied word for word from the approved document
 * "GrowChat Privacy Policy, Terms of Service, Refund and Cancellation Policy".
 * This is legal text: change it only when the approved document changes, and update the effective date with it.
 */

export type PolicyBlock =
  | { type: "paragraph"; text: string }
  | { type: "subheading"; text: string }
  | { type: "list"; items: string[] };

export interface PolicySection {
  number: number;
  title: string;
  blocks: PolicyBlock[];
}

export interface PolicyPart {
  /** Anchor on the page, e.g. /legal#refunds. Shared outside the app, so keep it stable. */
  id: string;
  label: string;
  title: string;
  sections: PolicySection[];
}

export const POLICY_TITLE = "GrowChat Privacy Policy, Terms of Service, Refund and Cancellation Policy";

export const POLICY_EFFECTIVE_DATE = "1 September 2026";

export const POLICY_INTRO: string[] = [
  "GrowChat is a business communication and customer engagement platform operated by Croissance Digital (PVT) Ltd, providing businesses with access to the official WhatsApp Business API, customer communication tools, campaign management, automation, artificial intelligence and supported third-party integrations.",
  "This policy explains how we handle personal information and sets out the terms governing GrowChat, including subscriptions, payments, onboarding, refunds and cancellations.",
  "By registering for or using GrowChat, you agree to the applicable terms of service, refund and cancellation conditions and acknowledge this Privacy Policy. Where consent is required for personal data processing, it will be obtained separately as appropriate."
];

export const POLICY_PARTS: PolicyPart[] = [
  {
    id: "privacy",
    label: "Part A",
    title: "Privacy Policy",
    sections: [
      {
        number: 1,
        title: "Information We Collect",
        blocks: [
          {
            type: "paragraph",
            text: "GrowChat may collect and process the following categories of information:"
          },
          {
            type: "subheading",
            text: "Business and account information"
          },
          {
            type: "list",
            items: [
              "Business name and registration information; account holder name, email and telephone number; business address; account credentials and user permissions; billing and subscription information; Meta Business Portfolio and WhatsApp Business Account information."
            ]
          },
          {
            type: "subheading",
            text: "Customer information"
          },
          {
            type: "list",
            items: [
              "Customer names and telephone numbers; customer contact databases uploaded by businesses; WhatsApp conversations and message history, including attachments where applicable; customer segmentation data and tags; customer interactions and communication preferences; campaign engagement information."
            ]
          },
          {
            type: "subheading",
            text: "Technical and usage information"
          },
          {
            type: "list",
            items: [
              "IP addresses; browser and device information; login activity; platform usage information; system logs; message delivery, read and failure statuses; cookies and similar technologies."
            ]
          },
          {
            type: "paragraph",
            text: "The information collected depends on the features used and permissions granted by the account holder."
          }
        ]
      },
      {
        number: 2,
        title: "How We Use Information",
        blocks: [
          {
            type: "paragraph",
            text: "GrowChat processes information for the following purposes:"
          },
          {
            type: "list",
            items: [
              "Creating and managing user accounts; facilitating customer communications; sending and scheduling WhatsApp campaigns; managing customer contact databases.",
              "Operating chatbots and automated workflows; providing AI-powered features; generating campaign reports and analytics.",
              "Processing subscriptions and payments; providing customer and technical support; improving platform performance and functionality.",
              "Detecting fraud, abuse and unauthorized access; complying with applicable legal and regulatory obligations."
            ]
          },
          {
            type: "paragraph",
            text: "Personal information is processed for specified purposes on an appropriate lawful basis, which may include performance of a contract, compliance with legal obligations, legitimate interests where permitted, or consent where required."
          }
        ]
      },
      {
        number: 3,
        title: "Data Ownership and Responsibilities",
        blocks: [
          {
            type: "paragraph",
            text: "Businesses retain their rights in their uploaded customer databases, business information and original content, subject to applicable individual privacy rights. GrowChat does not claim ownership of contact databases or business conversations merely because they are processed through the platform."
          },
          {
            type: "paragraph",
            text: "When processing customer information on behalf of a business, GrowChat generally acts as a data processor, while the subscribing business acts as the data controller. GrowChat may act as an independent controller for its own account administration, billing, security and legal compliance."
          },
          {
            type: "paragraph",
            text: "Businesses are responsible for:"
          },
          {
            type: "list",
            items: [
              "Collecting customer information lawfully and obtaining necessary consent and permissions.",
              "Maintaining accurate customer information and providing appropriate privacy notices.",
              "Respecting communication preferences and responding to applicable data protection requests."
            ]
          },
          {
            type: "paragraph",
            text: "GrowChat will not sell personal customer databases to third parties."
          }
        ]
      },
      {
        number: 4,
        title: "WhatsApp Business API and Meta Integration",
        blocks: [
          {
            type: "paragraph",
            text: "GrowChat integrates with the official WhatsApp Business API provided by Meta. Certain information may be processed by Meta and its associated infrastructure for messaging, business verification, template approval, message delivery and other WhatsApp services."
          },
          {
            type: "paragraph",
            text: "Users must comply with the applicable WhatsApp Business Terms of Service, WhatsApp Business Messaging Policy, WhatsApp Commerce Policy where applicable, Meta verification requirements and customer opt-in requirements."
          },
          {
            type: "paragraph",
            text: "GrowChat does not control Meta’s independent processing practices, decisions or policy changes. Users should review Meta’s applicable terms and privacy policies."
          }
        ]
      },
      {
        number: 5,
        title: "Third Party Services and Integrations",
        blocks: [
          {
            type: "paragraph",
            text: "GrowChat may use third-party service providers to deliver and maintain its services, including cloud hosting and infrastructure, Meta and WhatsApp Business API, payment processors, AI providers, analytics and monitoring services, email and notification services, and supported CRM and communication integrations."
          },
          {
            type: "paragraph",
            text: "Information may be shared with these providers where reasonably necessary for the requested services, subject to applicable contractual and legal safeguards. Third-party services may also be governed by their own privacy policies and terms."
          },
          {
            type: "paragraph",
            text: "GrowChat may disclose information when legally required or where otherwise lawfully necessary to protect rights, security or safety."
          }
        ]
      },
      {
        number: 6,
        title: "Artificial Intelligence and Automated Processing",
        blocks: [
          {
            type: "paragraph",
            text: "GrowChat may provide AI-powered features such as automated customer responses, conversation analysis, recommendations and chatbot functionality. Relevant business information and conversation content may be processed by AI service providers where necessary to deliver these features."
          },
          {
            type: "paragraph",
            text: "AI-generated responses may be inaccurate, incomplete or inappropriate. Businesses are responsible for configuring, monitoring and reviewing AI-generated communications and providing appropriate human oversight."
          },
          {
            type: "paragraph",
            text: "Users must not rely exclusively on AI-generated responses for medical, legal, financial or other high-risk professional decisions. Any processing of personal information for AI model training beyond providing the requested service must have an appropriate lawful basis and be disclosed where required."
          }
        ]
      },
      {
        number: 7,
        title: "Data Security",
        blocks: [
          {
            type: "paragraph",
            text: "GrowChat will take reasonable and appropriate technical and organizational measures to protect personal information against unauthorized access, alteration, disclosure, loss and misuse."
          },
          {
            type: "paragraph",
            text: "Users are responsible for maintaining secure credentials, restricting access to authorized personnel, managing permissions, protecting connected business accounts and promptly reporting suspected unauthorized access."
          },
          {
            type: "paragraph",
            text: "No internet-based platform can guarantee absolute security. Where a personal data breach occurs, GrowChat will take appropriate action and provide notifications as required by applicable law."
          }
        ]
      },
      {
        number: 8,
        title: "Data Retention",
        blocks: [
          {
            type: "paragraph",
            text: "GrowChat retains personal information for as long as reasonably necessary to provide active services, fulfil contractual obligations, maintain necessary business records, resolve disputes, prevent fraud and misuse, and comply with legal and regulatory obligations."
          },
          {
            type: "paragraph",
            text: "Following cancellation or termination, information may be retained temporarily for legitimate operational, security, backup or legal purposes. Personal information will subsequently be deleted or anonymized in accordance with applicable retention requirements."
          }
        ]
      },
      {
        number: 9,
        title: "Data Deletion and Account Removal",
        blocks: [
          {
            type: "paragraph",
            text: "Users may request account deletion and removal of associated personal information by contacting admin@croissance-digital.com. GrowChat may require identity or account ownership verification before processing a request."
          },
          {
            type: "paragraph",
            text: "Certain information may be retained for accounting and tax obligations, legal compliance, fraud prevention, dispute resolution or outstanding payment obligations. Deletion from GrowChat does not automatically delete information independently retained by Meta or other providers."
          },
          {
            type: "paragraph",
            text: "Businesses should export necessary records before requesting account deletion. GrowChat will handle customer data deletion or return requests consistent with the business’s lawful instructions and applicable obligations."
          }
        ]
      },
      {
        number: 10,
        title: "International Data Transfers",
        blocks: [
          {
            type: "paragraph",
            text: "GrowChat may use infrastructure and providers located outside Sri Lanka. Consequently, personal information may be processed or stored in other jurisdictions. Where applicable, GrowChat will implement appropriate safeguards and comply with relevant Sri Lankan cross-border data transfer requirements."
          }
        ]
      },
      {
        number: 11,
        title: "User Privacy Rights",
        blocks: [
          {
            type: "paragraph",
            text: "Subject to applicable law, individuals may have rights to:"
          },
          {
            type: "list",
            items: [
              "Access personal information and request correction of inaccurate information.",
              "Request deletion and withdraw consent where processing is based on consent.",
              "Object to certain processing activities, request information about processing and exercise other available rights."
            ]
          },
          {
            type: "paragraph",
            text: "Requests can be submitted to GrowChat support. Where GrowChat processes information on behalf of a subscribing business, the request may need to be directed to that business. Individuals may also contact the relevant data protection authority where applicable."
          }
        ]
      },
      {
        number: 12,
        title: "Cookies and Tracking Technologies",
        blocks: [
          {
            type: "paragraph",
            text: "GrowChat may use cookies and similar technologies for account authentication, login sessions, security and fraud prevention, user preferences, understanding usage and improving website and platform performance."
          },
          {
            type: "paragraph",
            text: "Where legally required, consent will be obtained before using non-essential cookies. Users may manage cookie preferences through available browser or platform settings."
          }
        ]
      },
      {
        number: 13,
        title: "Business Communications",
        blocks: [
          {
            type: "paragraph",
            text: "GrowChat may contact account holders regarding subscription renewals, payment reminders, account notifications, security alerts, platform updates, service interruptions, technical support, product announcements and promotional offers."
          },
          {
            type: "paragraph",
            text: "Users may opt out of non-essential promotional messages. Essential account, security and service-related notifications may continue."
          }
        ]
      }
    ]
  },
  {
    id: "terms",
    label: "Part B",
    title: "Terms of Service",
    sections: [
      {
        number: 14,
        title: "Eligibility and Account Registration",
        blocks: [
          {
            type: "paragraph",
            text: "GrowChat is intended for legitimate business and professional use. Users must provide accurate and complete information during registration and onboarding. The person registering a business account must have authority to act for that business."
          },
          {
            type: "paragraph",
            text: "GrowChat may request business registration documents, identity verification or other information required for account verification and regulatory compliance."
          }
        ]
      },
      {
        number: 15,
        title: "Platform Services",
        blocks: [
          {
            type: "paragraph",
            text: "Depending on the selected package, GrowChat may provide:"
          },
          {
            type: "list",
            items: [
              "Official WhatsApp Business API integration; bulk messaging; message template creation and management; campaign scheduling.",
              "Customer database management and segmentation; shared inbox and multi-user communication; chatbot configuration and AI-powered communication features.",
              "Campaign analytics; failed-message reporting and supported resending; supported social media and CRM integrations; other features introduced by GrowChat."
            ]
          },
          {
            type: "paragraph",
            text: "Feature availability, usage allowances and limitations may vary by subscription package."
          }
        ]
      },
      {
        number: 16,
        title: "Acceptable Use Policy",
        blocks: [
          {
            type: "paragraph",
            text: "Users must use GrowChat responsibly, lawfully and in accordance with applicable Meta and WhatsApp policies. The following activities are prohibited:"
          },
          {
            type: "list",
            items: [
              "Sending unsolicited messages or spam; using illegally obtained customer databases; sending fraudulent or misleading communications; impersonating individuals or businesses.",
              "Distributing malicious software or harmful content; promoting illegal products or services; sending prohibited or discriminatory content.",
              "Attempting to bypass Meta messaging restrictions; accessing another user’s account without authorization; interfering with platform security or infrastructure.",
              "Using GrowChat for unlawful or unauthorized activities."
            ]
          },
          {
            type: "paragraph",
            text: "GrowChat may restrict or suspend accounts involved in prohibited activities."
          }
        ]
      },
      {
        number: 17,
        title: "Customer Consent and Opt Out Management",
        blocks: [
          {
            type: "paragraph",
            text: "Businesses must obtain appropriate customer consent before initiating communications through WhatsApp or other supported channels and maintain records of permissions where required."
          },
          {
            type: "paragraph",
            text: "Uploading a customer database does not establish valid consent. Businesses must respect requests to stop promotional communications and maintain appropriate opt-out procedures. GrowChat is not responsible for a business’s failure to obtain valid consent or comply with applicable direct marketing requirements."
          }
        ]
      },
      {
        number: 18,
        title: "Message Templates and Approvals",
        blocks: [
          {
            type: "paragraph",
            text: "Certain WhatsApp messages require templates approved by Meta. GrowChat may facilitate template creation, submission and management, but final approval, rejection, categorization or suspension is determined by Meta."
          },
          {
            type: "paragraph",
            text: "GrowChat cannot guarantee template approval or approval timelines, continued availability, specific categorization or uninterrupted use of previously approved templates."
          },
          {
            type: "paragraph",
            text: "Template rejections or changes imposed by Meta do not automatically qualify users for refunds, subject to applicable statutory rights."
          }
        ]
      },
      {
        number: 19,
        title: "Message Delivery and Campaign Performance",
        blocks: [
          {
            type: "paragraph",
            text: "Successful message delivery may depend on recipient availability, valid telephone numbers, connectivity, Meta restrictions, recipient privacy preferences, account quality ratings, template approval status, messaging limits and platform availability."
          },
          {
            type: "paragraph",
            text: "GrowChat does not guarantee that every message will be delivered, read or responded to. Campaign results, sales, bookings, customer engagement and return on investment are not guaranteed."
          }
        ]
      },
      {
        number: 20,
        title: "Account Restrictions and Meta Policy Enforcement",
        blocks: [
          {
            type: "paragraph",
            text: "Using the official WhatsApp Business API does not eliminate the possibility of account restrictions or suspension. Meta may impose restrictions based on complaints, account quality, policy violations, messaging behaviour or other factors."
          },
          {
            type: "paragraph",
            text: "GrowChat does not control Meta’s enforcement decisions. Where reasonably possible, GrowChat may assist users in understanding restrictions or submitting support requests, but cannot guarantee reinstatement or removal of restrictions."
          }
        ]
      },
      {
        number: 21,
        title: "Platform Usage Allowances",
        blocks: [
          {
            type: "paragraph",
            text: "Packages may include defined allowances for bulk messaging, campaign processing, AI usage, automation workflows, data storage, API requests and other platform resources."
          },
          {
            type: "paragraph",
            text: "These allowances support platform performance, infrastructure management and fair resource allocation. GrowChat may offer additional allowances or package upgrades at applicable rates. Changes to existing contractual allowances will be communicated in accordance with the subscription terms and applicable legal requirements."
          }
        ]
      },
      {
        number: 22,
        title: "Service Availability and Maintenance",
        blocks: [
          {
            type: "paragraph",
            text: "GrowChat aims to maintain reliable service. Temporary interruptions may occur because of scheduled maintenance, updates, infrastructure failures, third-party API interruptions, Meta or WhatsApp outages, connectivity issues, security incidents or events outside GrowChat’s reasonable control."
          },
          {
            type: "paragraph",
            text: "GrowChat will make reasonable efforts to restore affected services. Unless otherwise agreed in writing, uninterrupted availability is not guaranteed."
          }
        ]
      },
      {
        number: 23,
        title: "Intellectual Property",
        blocks: [
          {
            type: "paragraph",
            text: "GrowChat retains ownership of its proprietary software, interfaces, branding, designs, documentation and technology. Users receive a limited, non-exclusive, non-transferable right to access the platform during their active subscription."
          },
          {
            type: "paragraph",
            text: "Users must not copy or redistribute proprietary software, reverse-engineer the platform except where legally permitted, resell unauthorized access, reproduce GrowChat branding without permission or create unauthorized copies."
          },
          {
            type: "paragraph",
            text: "Businesses retain rights to their original content, customer databases and uploaded materials."
          }
        ]
      }
    ]
  },
  {
    id: "refunds",
    label: "Part C",
    title: "Subscription Payment Refund and Cancellation Policy",
    sections: [
      {
        number: 24,
        title: "Subscription Fees",
        blocks: [
          {
            type: "paragraph",
            text: "Subscription fees are determined by the selected package, billing cycle, included features and usage allowances. Unless otherwise specified:"
          },
          {
            type: "list",
            items: [
              "Fees are payable in advance and prices for Sri Lankan customers are quoted in Sri Lankan Rupees (LKR).",
              "Applicable taxes may be charged where legally required.",
              "WhatsApp messaging charges may be billed separately; additional features and usage may incur additional charges."
            ]
          },
          {
            type: "paragraph",
            text: "Applicable fees will be communicated before purchase."
          }
        ]
      },
      {
        number: 25,
        title: "WhatsApp Messaging Charges",
        blocks: [
          {
            type: "paragraph",
            text: "Messaging charges are separate from GrowChat subscription fees unless expressly included in a package. Rates may vary by message category, recipient country, applicable Meta pricing, volumes, GrowChat rates and third-party charges."
          },
          {
            type: "paragraph",
            text: "GrowChat may revise messaging rates in response to Meta changes, exchange rate fluctuations or other operational costs. Applicable pricing changes will be communicated as required."
          }
        ]
      },
      {
        number: 26,
        title: "Subscription Renewals",
        blocks: [
          {
            type: "paragraph",
            text: "Subscriptions may renew according to the selected billing cycle. Where automatic renewal is enabled and authorized, the applicable fee may be charged automatically."
          },
          {
            type: "paragraph",
            text: "Users must maintain valid payment information and ensure timely payments. Failure to complete payment may result in temporary service restrictions or account suspension."
          }
        ]
      },
      {
        number: 27,
        title: "Seven Day Subscription Refund Policy",
        blocks: [
          {
            type: "paragraph",
            text: "GrowChat offers a seven-calendar-day refund request period for eligible first-time subscription purchases. The period begins on the date of initial subscription payment."
          },
          {
            type: "paragraph",
            text: "Refund requests must be submitted to GrowChat support within seven calendar days. Eligibility is subject to the following conditions:"
          },
          {
            type: "list",
            items: [
              "The request relates to an initial subscription purchase and is submitted within the specified period.",
              "The account has not been used for fraudulent, abusive or prohibited activities.",
              "The request does not relate to excluded charges outlined in this policy."
            ]
          },
          {
            type: "paragraph",
            text: "Approved refunds apply only to the eligible subscription fee. WhatsApp message credits, onboarding fees and separately purchased third-party services are excluded from this voluntary refund policy."
          },
          {
            type: "paragraph",
            text: "Requests submitted after the seven-day period are generally not eligible except where required by applicable law or expressly agreed by GrowChat."
          }
        ]
      },
      {
        number: 28,
        title: "Non Refundable Message Credits",
        blocks: [
          {
            type: "paragraph",
            text: "Purchased WhatsApp messaging credits and prepaid messaging balances are non-refundable, including unused balances, except where required by applicable law."
          },
          {
            type: "paragraph",
            text: "Message top-ups are valid until the current subscription period ends. Unused subscription messages and top-ups expire on that date and do not carry over when the subscription renews."
          },
          {
            type: "paragraph",
            text: "This includes marketing, utility, authentication and other supported messaging categories. Unused credits cannot be exchanged for cash or transferred to another account without prior written authorization. Customers are encouraged to purchase credits according to anticipated usage."
          }
        ]
      },
      {
        number: 29,
        title: "Onboarding and Setup Fees",
        blocks: [
          {
            type: "paragraph",
            text: "Where applicable, onboarding, setup and implementation fees cover resources required to configure and activate a business account. Services may include:"
          },
          {
            type: "list",
            items: [
              "WhatsApp Business API configuration; Meta Business Portfolio assistance; WhatsApp Business Account setup.",
              "Phone number registration assistance; business verification support; platform configuration; initial training and technical assistance."
            ]
          },
          {
            type: "paragraph",
            text: "Onboarding and setup fees become non-refundable once onboarding work has commenced, except where required by applicable law. This reflects the technical resources, staff time and administrative work allocated to onboarding."
          }
        ]
      },
      {
        number: 30,
        title: "Business Verification and Onboarding Delays",
        blocks: [
          {
            type: "paragraph",
            text: "Certain onboarding activities depend on Meta, WhatsApp and other providers. Businesses are responsible for accurate information, valid documentation and necessary account access."
          },
          {
            type: "paragraph",
            text: "GrowChat cannot guarantee specific approval timelines for Meta Business verification, WhatsApp Business Account approval, phone number registration, display name approval, template approval or third-party integration approvals."
          },
          {
            type: "paragraph",
            text: "Delays or rejections due to third-party decisions, incomplete documents or customer-side issues do not automatically qualify users for refunds. Nothing in this section limits applicable statutory rights."
          }
        ]
      },
      {
        number: 31,
        title: "Failed Messages and Messaging Credit Adjustments",
        blocks: [
          {
            type: "paragraph",
            text: "GrowChat may provide reporting tools to identify failed messages and supported options to resend eligible messages. Charges and credit deductions are determined by applicable billing rules and chargeable messaging events."
          },
          {
            type: "paragraph",
            text: "A failed message does not automatically qualify for a cash refund. Where a message has been incorrectly charged, GrowChat will investigate and provide an appropriate correction, credit adjustment or refund where applicable."
          }
        ]
      },
      {
        number: 32,
        title: "Non Refundable Charges",
        blocks: [
          {
            type: "paragraph",
            text: "Subject to applicable law, the following charges are generally non-refundable:"
          },
          {
            type: "list",
            items: [
              "Purchased WhatsApp messaging credits, including unused balances.",
              "Onboarding and setup fees after work has commenced; completed customization and implementation services.",
              "Consumed AI or additional usage credits; separately purchased third-party services.",
              "Subscription renewals outside applicable refund conditions and subscription payments outside the seven-day refund period."
            ]
          },
          {
            type: "paragraph",
            text: "These exclusions do not apply where a refund or other remedy is required by law."
          }
        ]
      },
      {
        number: 33,
        title: "Refund Request Procedure",
        blocks: [
          {
            type: "paragraph",
            text: "Customers must contact admin@croissance-digital.com and provide:"
          },
          {
            type: "list",
            items: [
              "Registered business name and registered email address or telephone number.",
              "Payment date, payment reference or invoice number and reason for the refund request."
            ]
          },
          {
            type: "paragraph",
            text: "GrowChat may request additional information to verify the transaction. Approved refunds will generally be processed within 14 business days using the original payment method where technically possible. Banks or payment providers may require additional processing time."
          }
        ]
      },
      {
        number: 34,
        title: "Duplicate and Incorrect Payments",
        blocks: [
          {
            type: "paragraph",
            text: "If a customer is charged more than once for the same subscription or experiences an incorrect deduction, GrowChat will investigate the transaction. Verified duplicate payments and incorrect charges will be refunded or corrected as appropriate."
          },
          {
            type: "paragraph",
            text: "These corrections are not restricted by the voluntary seven-day subscription refund period."
          }
        ]
      },
      {
        number: 35,
        title: "Subscription Cancellation",
        blocks: [
          {
            type: "paragraph",
            text: "Customers may request cancellation at any time through available account settings or by contacting GrowChat support."
          },
          {
            type: "paragraph",
            text: "Following cancellation:"
          },
          {
            type: "list",
            items: [
              "The subscription will not renew for the next billing cycle.",
              "Access remains available until the end of the current paid billing period unless the account is otherwise lawfully suspended.",
              "Unused subscription days do not normally qualify for a prorated refund; unused messaging credits remain non-refundable, subject to applicable law."
            ]
          },
          {
            type: "paragraph",
            text: "Cancellation requests must be submitted before the next scheduled renewal to avoid further subscription charges. Customers are responsible for exporting necessary business information before subscription expiry."
          }
        ]
      },
      {
        number: 36,
        title: "Subscription Upgrades and Downgrades",
        blocks: [
          {
            type: "paragraph",
            text: "Customers may request upgrades or downgrades to available packages. Applicable charges, feature changes, allowances and effective dates will be communicated before the change is completed. A downgrade does not automatically qualify the customer for a refund of previously paid fees."
          }
        ]
      },
      {
        number: 37,
        title: "Pricing Changes",
        blocks: [
          {
            type: "paragraph",
            text: "GrowChat reserves the right to revise subscription prices, messaging rates, usage allowances and additional service charges. Material changes will be communicated in advance where required by law or contractual obligations."
          },
          {
            type: "paragraph",
            text: "Subscription price changes generally apply from the next billing cycle unless otherwise agreed. Third-party messaging rate changes may take effect according to the applicable provider’s pricing schedule. Customers who do not wish to continue under revised subscription pricing may cancel before renewal."
          }
        ]
      }
    ]
  },
  {
    id: "legal-conditions",
    label: "Part D",
    title: "Account Suspension Liability and Legal Conditions",
    sections: [
      {
        number: 38,
        title: "Account Suspension and Termination",
        blocks: [
          {
            type: "paragraph",
            text: "GrowChat may suspend or terminate access where reasonably necessary due to outstanding payments, fraudulent or unlawful activities, serious or repeated policy violations, unauthorized access, security threats, Meta-imposed restrictions, misuse of customer information or activities that threaten platform stability or other users."
          },
          {
            type: "paragraph",
            text: "Where reasonably possible, GrowChat will provide notice and an opportunity to resolve the issue. Immediate suspension may be necessary for security threats, unlawful activity or serious violations. Refund entitlement following suspension or termination will be determined in accordance with applicable law and this policy."
          }
        ]
      },
      {
        number: 39,
        title: "Limitation of Liability",
        blocks: [
          {
            type: "paragraph",
            text: "To the extent permitted by applicable law, GrowChat shall not be liable for indirect, incidental or consequential losses arising from:"
          },
          {
            type: "list",
            items: [
              "Loss of sales or business opportunities, customer dissatisfaction or campaign underperformance.",
              "Third-party service interruptions, Meta account restrictions or delivery failures outside GrowChat’s reasonable control.",
              "Incorrect customer information provided by users, unauthorized access resulting from compromised user credentials or decisions based solely on AI-generated information."
            ]
          },
          {
            type: "paragraph",
            text: "Nothing in this policy excludes or restricts liability that cannot lawfully be excluded or restricted."
          }
        ]
      },
      {
        number: 40,
        title: "Force Majeure",
        blocks: [
          {
            type: "paragraph",
            text: "GrowChat shall not be responsible for delays or failures caused by events beyond its reasonable control, including natural disasters, internet or telecommunications failures, government restrictions, widespread cyber incidents, third-party infrastructure outages and major disruptions to Meta or WhatsApp services."
          },
          {
            type: "paragraph",
            text: "GrowChat will take reasonable steps to minimize service disruption where possible."
          }
        ]
      },
      {
        number: 41,
        title: "Governing Law and Dispute Resolution",
        blocks: [
          {
            type: "paragraph",
            text: "This policy shall be governed by the applicable laws of the Democratic Socialist Republic of Sri Lanka."
          },
          {
            type: "paragraph",
            text: "GrowChat and its customers are encouraged to resolve disputes through good-faith communication and reasonable negotiation. Unresolved disputes may be referred to competent courts or relevant authorities in Sri Lanka."
          },
          {
            type: "paragraph",
            text: "Nothing in this policy restricts any mandatory consumer protection rights, data protection rights or other legal remedies available under applicable law."
          }
        ]
      },
      {
        number: 42,
        title: "Changes to This Policy",
        blocks: [
          {
            type: "paragraph",
            text: "GrowChat may update this policy to reflect platform improvements, new features and integrations, Meta or WhatsApp changes, regulatory developments, operational requirements and changes to pricing or commercial conditions."
          },
          {
            type: "paragraph",
            text: "Material changes will be communicated through appropriate channels where required. Updated policies will display a revised effective date. Where legally required, additional consent will be obtained."
          }
        ]
      },
      {
        number: 43,
        title: "Contact Information",
        blocks: [
          {
            type: "paragraph",
            text: "For privacy inquiries, subscription assistance, refund requests, account cancellations or other concerns, please contact:"
          },
          {
            type: "subheading",
            text: "GrowChat"
          },
          {
            type: "paragraph",
            text: "Operated by: Croissance Digital (PVT) Ltd"
          },
          {
            type: "paragraph",
            text: "Email: admin@croissance-digital.com"
          },
          {
            type: "paragraph",
            text: "Telephone: +94 74 415 4101"
          },
          {
            type: "paragraph",
            text: "Website: https://growchat.croissance-digital.com/"
          },
          {
            type: "paragraph",
            text: "By registering for and using GrowChat, users acknowledge that they have read and understood the applicable Privacy Policy, Terms of Service and Refund and Cancellation Policy."
          }
        ]
      }
    ]
  }
];
