/**
 * Centralized query key management
 * Provides consistent query keys across the application
 */

export const queryKeys = {
  // Products
  products: {
    all: ['products'] as const,
    lists: () => [...queryKeys.products.all, 'list'] as const,
    list: (filters?: any, pagination?: any) => [...queryKeys.products.lists(), { filters, pagination }] as const,
    details: () => [...queryKeys.products.all, 'detail'] as const,
    detail: (id: number) => [...queryKeys.products.details(), id] as const,
    count: (filters?: any) => [...queryKeys.products.all, 'count', filters] as const,
    exists: (id: number) => [...queryKeys.products.all, 'exists', id] as const,
    infinite: (filters?: any) => [...queryKeys.products.all, 'infinite', filters] as const,
    search: (term?: string) => [...queryKeys.products.all, 'search', term] as const,
  },

  // Categories
  categories: {
    all: ['categories'] as const,
    lists: () => [...queryKeys.categories.all, 'list'] as const,
    list: (filters?: any) => [...queryKeys.categories.lists(), filters] as const,
    details: () => [...queryKeys.categories.all, 'detail'] as const,
    detail: (id: number) => [...queryKeys.categories.details(), id] as const,
  },

  // Users
  users: {
    all: ['users'] as const,
    lists: () => [...queryKeys.users.all, 'list'] as const,
    list: (filters?: any) => [...queryKeys.users.lists(), filters] as const,
    details: () => [...queryKeys.users.all, 'detail'] as const,
    detail: (id: string) => [...queryKeys.users.details(), id] as const,
    profile: () => [...queryKeys.users.all, 'profile'] as const,
  },

  // Team (CompanyAdmin — users within the caller's own company)
  team: {
    all: ['team'] as const,
    lists: () => [...queryKeys.team.all, 'list'] as const,
    list: (filters?: any) => [...queryKeys.team.lists(), filters] as const,
    details: () => [...queryKeys.team.all, 'detail'] as const,
    detail: (id: string) => [...queryKeys.team.details(), id] as const,
  },

  // Companies (SuperAdmin)
  companies: {
    all: ['companies'] as const,
    lists: () => [...queryKeys.companies.all, 'list'] as const,
    list: (filters?: any) => [...queryKeys.companies.lists(), filters] as const,
    details: () => [...queryKeys.companies.all, 'detail'] as const,
    detail: (id: string) => [...queryKeys.companies.details(), id] as const,
  },

  // WABA connections (SuperAdmin)
  wabaConnections: {
    all: ['waba-connections'] as const,
    lists: () => [...queryKeys.wabaConnections.all, 'list'] as const,
    list: (filters?: any) => [...queryKeys.wabaConnections.lists(), filters] as const,
    details: () => [...queryKeys.wabaConnections.all, 'detail'] as const,
    detail: (id: string) => [...queryKeys.wabaConnections.details(), id] as const,
  },

  // Plans (SuperAdmin — platform subscription catalog)
  plans: {
    all: ['plans'] as const,
    lists: () => [...queryKeys.plans.all, 'list'] as const,
    list: (filters?: any) => [...queryKeys.plans.lists(), filters] as const,
    details: () => [...queryKeys.plans.all, 'detail'] as const,
    detail: (id: string) => [...queryKeys.plans.details(), id] as const,
  },

  // Packages (SuperAdmin — message-credit add-on catalog)
  packages: {
    all: ['packages'] as const,
    lists: () => [...queryKeys.packages.all, 'list'] as const,
    list: (filters?: any) => [...queryKeys.packages.lists(), filters] as const,
    details: () => [...queryKeys.packages.all, 'detail'] as const,
    detail: (id: string) => [...queryKeys.packages.details(), id] as const,
  },

  // Subscriptions (SuperAdmin — company ↔ plan assignments)
  subscriptions: {
    all: ['subscriptions'] as const,
    lists: () => [...queryKeys.subscriptions.all, 'list'] as const,
    list: (filters?: any) => [...queryKeys.subscriptions.lists(), filters] as const,
    forCompany: (companyId: string) =>
      [...queryKeys.subscriptions.all, 'company', companyId] as const,
    packageHistory: (companyId: string) =>
      [...queryKeys.subscriptions.all, 'package-history', companyId] as const,
    subscriptionHistory: (companyId: string) =>
      [...queryKeys.subscriptions.all, 'subscription-history', companyId] as const,
  },

  // My subscription (tenant — the caller's own plan + usage)
  mySubscription: {
    all: ['my-subscription'] as const,
    current: () => [...queryKeys.mySubscription.all, 'current'] as const,
    invoices: () => [...queryKeys.mySubscription.all, 'invoices'] as const,
    subscriptionHistory: () => [...queryKeys.mySubscription.all, 'subscription-history'] as const,
    availablePlans: () => [...queryKeys.mySubscription.all, 'available-plans'] as const,
    availableTopUps: () => [...queryKeys.mySubscription.all, 'available-top-ups'] as const,
  },

  // FX (display-only reference rates for showing a dirham equivalent beside USD prices)
  fx: {
    all: ['fx'] as const,
    usdToAed: () => [...queryKeys.fx.all, 'usd-aed'] as const,
  },

  // Contacts (CompanyAdmin — the caller's own company)
  contacts: {
    all: ['contacts'] as const,
    lists: () => [...queryKeys.contacts.all, 'list'] as const,
    list: (filters?: any) => [...queryKeys.contacts.lists(), filters] as const,
    details: () => [...queryKeys.contacts.all, 'detail'] as const,
    detail: (id: string) => [...queryKeys.contacts.details(), id] as const,
  },

  // Contact lists (CompanyAdmin — the caller's own company)
  contactLists: {
    all: ['contact-lists'] as const,
    lists: () => [...queryKeys.contactLists.all, 'list'] as const,
    list: (filters?: any) => [...queryKeys.contactLists.lists(), filters] as const,
    details: () => [...queryKeys.contactLists.all, 'detail'] as const,
    detail: (id: string) => [...queryKeys.contactLists.details(), id] as const,
  },

  // Templates (CompanyAdmin — WhatsApp message templates)
  templates: {
    all: ['templates'] as const,
    lists: () => [...queryKeys.templates.all, 'list'] as const,
    list: (filters?: any) => [...queryKeys.templates.lists(), filters] as const,
    // Approved, text-only templates — what a chatbot follow-up or handoff alert may use.
    approved: () => [...queryKeys.templates.all, 'approved'] as const,
    details: () => [...queryKeys.templates.all, 'detail'] as const,
    detail: (id: string) => [...queryKeys.templates.details(), id] as const,
  },

  // Messages (CompanyAdmin — outbound messages to contacts)
  messages: {
    all: ['messages'] as const,
    lists: () => [...['messages'], 'list'] as const,
    list: (filters?: any) => [...['messages', 'list'], filters] as const,
    myWabaConnections: () => ['my-waba-connections', 'active'] as const,
  },

  // Conversations (CompanyAdmin — WhatsApp inbox threads)
  conversations: {
    all: ['conversations'] as const,
    lists: () => [...queryKeys.conversations.all, 'list'] as const,
    list: (filters?: any) => [...queryKeys.conversations.lists(), filters] as const,
    detail: (id: string) => [...queryKeys.conversations.all, 'detail', id] as const,
    messages: (id: string) => [...queryKeys.conversations.all, 'messages', id] as const,
    assignees: () => [...queryKeys.conversations.all, 'assignees'] as const,
    tags: () => [...queryKeys.conversations.all, 'tags'] as const,
    quickReplies: () => [...queryKeys.conversations.all, 'quick-replies'] as const,
  },

  // Campaigns (CompanyAdmin — bulk WhatsApp messaging campaigns)
  campaigns: {
    all: ['campaigns'] as const,
    lists: () => [...queryKeys.campaigns.all, 'list'] as const,
    list: (filters?: any) => [...queryKeys.campaigns.lists(), filters] as const,
    details: () => [...queryKeys.campaigns.all, 'detail'] as const,
    detail: (id: string) => [...queryKeys.campaigns.details(), id] as const,
    recipients: (id: string, filters?: any) =>
      [...queryKeys.campaigns.detail(id), 'recipients', filters] as const,
  },

  // Connections (CompanyAdmin — own WABA phone number connections)
  connections: {
    all: ['connections'] as const,
    list: () => [...queryKeys.connections.all, 'list'] as const,
  },

  // Notifications (CompanyAdmin — in-app notification feed)
  notifications: {
    all: ['notifications'] as const,
    lists: () => [...queryKeys.notifications.all, 'list'] as const,
    list: (filters?: any) => [...queryKeys.notifications.lists(), filters] as const,
  },

  // Stats/Analytics
  stats: {
    all: ['stats'] as const,
    dashboard: () => [...queryKeys.stats.all, 'dashboard'] as const,
    inventory: () => [...queryKeys.stats.all, 'inventory'] as const,
  },

  // Monitoring (Phase 10.2 — SuperAdmin cross-tenant health dashboard)
  monitoring: {
    all: ['monitoring'] as const,
    companyHealth: () => [...queryKeys.monitoring.all, 'company-health'] as const,
  },

  // Analytics (Phase 9 — message metrics, campaign performance, cost analytics)
  analytics: {
    all: ['analytics'] as const,
    messages: (from?: string, to?: string) => [...queryKeys.analytics.all, 'messages', { from, to }] as const,
    campaigns: (from?: string, to?: string) => [...queryKeys.analytics.all, 'campaigns', { from, to }] as const,
    costs: (from?: string, to?: string) => [...queryKeys.analytics.all, 'costs', { from, to }] as const,
  },

  // Admin reports (SuperAdmin — packages purchased, balances, dashboard, usage)
  adminReports: {
    all: ['admin-reports'] as const,
    dashboard: () => [...queryKeys.adminReports.all, 'dashboard'] as const,
    packages: (from?: string, to?: string) => [...queryKeys.adminReports.all, 'packages', { from, to }] as const,
    balances: () => [...queryKeys.adminReports.all, 'balances'] as const,
    usage: (from?: string, to?: string) => [...queryKeys.adminReports.all, 'usage', { from, to }] as const,
  },

  // ── Chatbot, calendar and clinic CRM (plan 005) ─────────────────────────

  // Whether the caller's plan includes the chatbot / calendar, and whether the platform switch is on
  botAccess: {
    all: ['bot-access'] as const,
  },

  // Auto-reply rules (CompanyAdmin — the chatbot's rule set)
  autoReplyRules: {
    all: ['auto-reply-rules'] as const,
    list: () => [...queryKeys.autoReplyRules.all, 'list'] as const,
    details: () => [...queryKeys.autoReplyRules.all, 'detail'] as const,
    detail: (id: string) => [...queryKeys.autoReplyRules.details(), id] as const,
  },

  // The AI assistant (CompanyAdmin — business profile + prepared answers)
  botProfile: {
    all: ['bot-profile'] as const,
    profile: () => [...queryKeys.botProfile.all, 'profile'] as const,
    faqs: () => [...queryKeys.botProfile.all, 'faqs'] as const,
    links: () => [...queryKeys.botProfile.all, 'links'] as const,
    prompt: () => [...queryKeys.botProfile.all, 'prompt'] as const,
  },

  // Clinic CRM connection (CompanyAdmin — the bot books into the clinic's CRM)
  clinicCrm: {
    all: ['clinic-crm'] as const,
    settings: () => [...queryKeys.clinicCrm.all, 'settings'] as const,
    treatments: () => [...queryKeys.clinicCrm.all, 'treatments'] as const,
    // SuperAdmin: one company's connection.
    company: (companyId: string) => [...queryKeys.clinicCrm.all, 'company', companyId] as const,
  },

  // Calendar (CompanyAdmin — bookable services, opening hours, availability, bookings)
  calendar: {
    all: ['calendar'] as const,
    settings: () => [...queryKeys.calendar.all, 'settings'] as const,
    types: (enabledOnly?: boolean) => [...queryKeys.calendar.all, 'types', { enabledOnly }] as const,
    blackouts: (from?: string, to?: string) => [...queryKeys.calendar.all, 'blackouts', { from, to }] as const,
    availability: (typeId?: string, from?: string, to?: string) =>
      [...queryKeys.calendar.all, 'availability', { typeId, from, to }] as const,
    appointments: (from?: string, to?: string, includeCancelled?: boolean) =>
      [...queryKeys.calendar.all, 'appointments', { from, to, includeCancelled }] as const,
  },
} as const
