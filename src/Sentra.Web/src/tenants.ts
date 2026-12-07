/** The tenants the app offers until sign-in decides which tenant a user belongs to. */
export const tenants = ['contoso', 'fabrikam'] as const;

export type Tenant = (typeof tenants)[number];

export function isTenant(value: string): value is Tenant {
  return tenants.some(tenant => tenant === value);
}
