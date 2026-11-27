// Data for BankSearchInput, kept in its own file so that BankSearchInput.tsx exports components only
// (React Fast Refresh needs that, see react-refresh/only-export-components).

export interface BankEntry {
  name: string
  url: string
  blz?: string
  bic?: string
}

// Hand-curated selection of common banks (shortened names, no branch noise). This is the only
// built-in bank list: every other bank is entered by hand (name, BLZ and FinTS URL) and the form
// says where to find the URL. An entry without a BLZ leaves the BLZ field empty on
// purpose (the bank serves many BLZ values): the user enters their own.
export const COMMON_BANKS: BankEntry[] = [
  { name: 'Deutsche Bank',                           url: 'https://fints.deutsche-bank.de',                          bic: 'DEUTDEFFXXX' },
  { name: 'Postbank',                                url: 'https://fints.postbank.de/fints',            blz: '20010020', bic: 'PBNKDEFFXXX' },
  { name: 'Commerzbank',                             url: 'https://fints.commerzbank.de/fints',                       bic: 'COBADEFFXXX' },
  { name: 'Comdirect',                               url: 'https://fints.comdirect.de/fints',           blz: '20041155', bic: 'COMDEDHHXXX' },
  { name: 'ING',                                     url: 'https://fints.ing.de/fints/',                blz: '50010517', bic: 'INGDDEFFXXX' },
  { name: 'DKB (Deutsche Kreditbank)',               url: 'https://fints.dkb.de/fints',                 blz: '12030000', bic: 'BYLADEM1001' },
  { name: 'HypoVereinsbank (UniCredit)',             url: 'https://hbci-pintan.hypovereinsbank.de/cgi-bin/hbciservlet', blz: '70020270', bic: 'HYVEDEMMXXX' },
  { name: 'Volksbank Raiffeisenbank (Atruvia Nord)', url: 'https://fints1.atruvia.de/cgi-bin/hbciservlet' },
  { name: 'Volksbank Raiffeisenbank (Atruvia Süd)', url: 'https://fints2.atruvia.de/cgi-bin/hbciservlet' },
  { name: 'Berliner Sparkasse',                      url: 'https://banking-be1.s-fints-pt-be.de/fints30',  blz: '10050000', bic: 'BELADEBEXXX' },
  { name: 'Hamburger Sparkasse (Haspa)',             url: 'https://banking-hh7.s-fints-pt-hh.de/fints30',  blz: '20050550', bic: 'HASPDEHHXXX' },
  { name: 'Apobank',                                 url: 'https://fints.apobank.de/FinTs30PinTanHttpGate', blz: '30060601', bic: 'DAAEDEDDXXX' },
  { name: 'Santander',                               url: 'https://fints.santander.de/fints',           blz: '31010833', bic: 'SCFBDE33XXX' },
  { name: 'Targobank',                               url: 'https://fints.targobank.de/fints',           blz: '30020900', bic: 'CMCIDEDDXXX' },
  { name: 'GLS Bank',                                url: 'https://fints1.atruvia.de/cgi-bin/hbciservlet', blz: '43060967', bic: 'GENODEM1GLS' },
  { name: 'Sparda-Bank (Atruvia)',                   url: 'https://fints1.atruvia.de/cgi-bin/hbciservlet' },
  { name: 'PSD Bank (Atruvia)',                      url: 'https://fints1.atruvia.de/cgi-bin/hbciservlet' },
  { name: 'BW-Bank',                                 url: 'https://banking-bw4.s-fints-pt-bw.de/fints30',  blz: '60050101', bic: 'SOLADEST600' },
  { name: 'Mittelbrandenburgische Sparkasse',        url: 'https://banking-bb1.s-fints-pt-bb.de/fints30',  blz: '16050000', bic: 'WELADED1PMB' },
  { name: 'Sparkasse KölnBonn',                     url: 'https://banking-nw5.s-fints-pt-nw.de/fints30',  blz: '37050198', bic: 'COLSDE33XXX' },
  { name: 'Frankfurter Sparkasse',                  url: 'https://banking-he3.s-fints-pt-he.de/fints30',  blz: '50050201', bic: 'HELADEF1822' },
]

/**
 * Banks of the built-in list that match what the user typed: an all-digit query matches the start of the BLZ, anything else matches
 * a part of the name. An empty query lists every bank.
 */
export function searchBanks(query: string): BankEntry[] {
  const q = query.trim().toLowerCase()
  if (!q) return COMMON_BANKS
  const digits = /^\d+$/.test(q)
  return COMMON_BANKS.filter((b) => (digits ? (b.blz?.startsWith(q) ?? false) : b.name.toLowerCase().includes(q)))
}
