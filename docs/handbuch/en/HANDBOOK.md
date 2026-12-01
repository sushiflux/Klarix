---
title: Klarix
subtitle: Handbook
tagline: Your household budget on your own server – how to set up Klarix and use it every day.
version: auto
date: auto
status: Draft for the next release
copyright: © 2026 SushiFlux
lang: en
---

# 1 What Klarix does for you {#start}

Klarix is a **household budget app** that you run yourself. It runs on a server of your own – for example a small home server (NAS) or a computer in your office – and you open it in your browser.

This is what Klarix can do:

- **Connect your bank directly:** Klarix fetches your transactions itself from your German bank. It uses **FinTS** (an interface through which banks open their accounts to programs). No middleman is involved.
- **Sort your transactions:** Every booking gets a category, for example "Groceries" or "Housing".
- **Plan:** You set monthly budgets, follow savings goals and keep an eye on loans.
- **Analyse:** The dashboard shows your balance, income, expenses and charts.
- **Spot the unusual:** Klarix reports unusually high spending and subscriptions that have become more expensive.
- **Share it with several people:** Every person has their own account with their own data. You can protect it with a password, an authenticator code or a passkey.

Your data stays on your server. Klarix does not send it to third parties (chapter {{chapter:privacy}}).

> [!NOTE] This handbook describes what Klarix can do today. It only names functions that are built.

## 1.1 How to read this handbook

- If you **use** Klarix, read chapters 2 to 15.
- If you **install and run** Klarix, also read chapters 16 to 19.
- This handbook explains technical terms the first time they appear. At the end there is a list of all terms (chapter 21).
- Every page of Klarix has its own chapter. The question mark and the book symbol at the top right of Klarix take you straight there (section 3.3).

# 2 First start and sign-in {#first-start}

## 2.1 Setting up the first administrator account

On the very first visit there is no account yet. Klarix deliberately has no default account like "admin/admin". You set up the first account yourself. It gets the role **Administrator** (chapter {{chapter:admin}}).

So that not everybody who knows the address can create the first account, you need a **setup code**. This is a code of 32 characters that Klarix writes into its log and into a file on every start as long as no account exists.

1. Open Klarix in your browser, for example at `http://your-server:8080`.
2. Get the code. With Docker and Unraid it is in Klarix's **log** (sections 16.2 and 16.3). The line starts with "Ersteinrichtung offen". Alternatively it is in the file `setup-code.txt` in the data folder. With Docker this is `/data/setup-code.txt`, on Unraid `/mnt/user/appdata/klarix/setup-code.txt`, with the Windows installer `klarix-data\setup-code.txt` in the installation folder. With the Windows installer there is no visible log, so use the file.
3. Copy the code. It looks like this: `XXXX-XXXX-XXXX-XXXX-XXXX-XXXX-XXXX-XXXX`.
4. In Klarix, enter a username, a password (twice) and the setup code ({{fig:login-setup}}).
5. Click **Set up and sign in**.

![Setting up the first administrator account with the setup code](bilder/login-setup.png "The setup form with the fields Username, Password, Repeat password and Setup code")

The **log** is the output Klarix writes while it runs. The code is in it as long as no account exists. It is valid only as long as the file `setup-code.txt` exists, so an old log entry is worthless after the setup. Upper and lower case, dashes and spaces do not matter when you type it. After the setup Klarix deletes the file. The code works only once.

> [!TIP] Choose a long password that you use nowhere else. You see the rules while you type, below the field.

## 2.2 Signing in

1. Open Klarix in your browser.
2. Enter your username and password ({{fig:login}}).
3. Click **Sign in**.

![The sign-in page](bilder/login.png "The sign-in page with Username, Password, Sign in and Sign in with passkey")

Above the sign-in card you see the lettering "Klarix" with the coloured x, and below it the line "Your finances – clear at a glance". The picture shows only the card.

With **Sign in with passkey** you sign in without a password if you have set up a passkey (section 13.5). With **DE | EN** in the card, to the right of the heading, you switch between German and English.

If you have turned on two-factor sign-in, Klarix then asks for the 6-digit code from your authenticator app. You can use a recovery code or a security key instead.

> [!NOTE] If you enter a wrong password or a wrong code five times in a row, Klarix locks this account for 15 minutes. Every further lock lasts twice as long, 4 hours at most. This protects you from people guessing passwords.

## 2.3 When Klarix asks something of you

Sometimes Klarix sends you to a page after signing in before you may continue:

- **Set a new password:** An administrator created or reset your password and requires you to choose your own.
- **Set up two-factor authentication:** The administrator made two-factor sign-in mandatory. You set it up now (section 13.4).

Only then does the rest of Klarix open.

## 2.4 Signed out automatically

If you do nothing for 8 minutes, a window warns you ("Session about to expire"). With **Stay signed in** you carry on. Otherwise Klarix signs you out after 2 more minutes. This protects you if you leave the computer unlocked.

# 3 The interface {#interface}

## 3.1 Layout

On every page Klarix has three parts ({{fig:layout}}):

1. The **sidebar** on the left: from here you go to all pages.
2. The **top bar** at the top: it has help, the manual, a notice about updates and your user menu.
3. The **content**: here you see and edit your data.

![The layout of Klarix](bilder/layout.png "The dashboard with the sidebar on the left, the top bar at the top and the content")

In the sidebar all pages stand one below the other. Every page has its own entry:

| Entry | What it is for |
|---|---|
| Dashboard | Overview of balance, income and expenses (chapter {{chapter:dashboard}}) |
| Accounts | Add and fetch bank accounts (chapter {{chapter:accounts}}) |
| Transactions | See, search and sort all bookings (chapter {{chapter:transactions}}) |
| Budget planner | Set monthly budgets (chapter {{chapter:budget}}) |
| Savings goals | Create goals and put money aside (chapter {{chapter:goals}}) |
| Loans | Follow loans and repayments (chapter {{chapter:debts}}) |
| Categories | Manage categories and payment methods (chapter {{chapter:categories}}) |
| Anomalies | Unusual spending and subscriptions that became more expensive (chapter {{chapter:anomalies}}) |

At the very bottom of the sidebar are two more entries:

- **App administration:** settings for the whole installation. Only administrators see this entry (chapter {{chapter:admin}}).
- **Light or dark:** the button switches the colour scheme. Its label names the design it switches to: "Dark theme" switches to dark, "Light theme" to light. It is a button and not a page, so it is never marked as the current page.

You do not find your personal settings in the sidebar but in the user menu at the top (section 3.4).

As long as you have not added an account, Transactions, Budget planner, Savings goals, Loans, Categories and Anomalies are greyed out. Klarix then tells you to add an account first.

The **Budget planner** entry shows a small number when budgets are over their limit this month. It counts the over-limit budgets of the selected account (section 4.1). In the narrow rail you see a dot on the icon instead.

With the arrow at the top of the sidebar you fold it into a narrow rail. Klarix remembers this. At the top of the unfolded sidebar you see the lettering "Klarix" with the coloured x; in the narrow rail you see only the x. On small screens (a phone, for example) the sidebar becomes a menu that you open with the menu symbol at the top left.

## 3.2 The top bar

![The top bar](bilder/topbar.png "The symbols of the top bar from left to right, numbered 1 to 5")

From left to right ({{fig:topbar}}):

1. **Question mark (live help):** shows the hints of the current page (section 3.3).
2. **Book:** opens this handbook in a new tab, right at the chapter of the current page.
3. **Update notice:** administrators only. It shows whether a new Klarix version is available (section 14.5).
4. **Gear:** administrators only. Leads to the app administration.
5. **Your name:** opens the user menu. Next to it you sign out with the arrow symbol. Signing out always ends your session, even if you have not done anything for a long time.

## 3.3 Live help and handbook

The **live help** explains Klarix on the real controls.

- On the first start Klarix shows a short introduction with 6 steps ({{fig:helper-intro}}).
- After that every page shows its hints once: the page dims, a frame marks a control and a small card explains it ({{fig:helper-hint}}).
- With the question mark at the top right you bring up the hints of the current page at any time.
- On the first card of every page you can choose **Skip**. The right arrow key goes on, Esc stops.
- At the last step, the link **Open manual** leads to the matching chapter of this handbook.

![The introduction on the first start](bilder/helper-intro.png "The window of the introduction showing step 1 of 6")

![A hint of the live help on a control](bilder/helper-hint.png "The dimmed page, a frame around the account selection and a card with the explanation")

Under "Settings" on the tab "Help and info" you restart the introduction and all hints from the beginning (section 13.6).

The **handbook** is part of Klarix. You do not need an internet connection for it. It appears in the language in which Klarix is currently shown. At the top of the handbook you download it as a PDF or switch the language.

## 3.4 The user menu

A click on your name opens the menu ({{fig:usermenu}}).

![The user menu](bilder/usermenu.png "The open user menu with Settings and Language DE and EN")

- **Settings** opens your personal settings (chapter {{chapter:account}}).
- **Language:** switches between **DE** (German) and **EN** (English).

You do not set light or dark in the menu but with the button at the bottom of the sidebar (section 3.1) or in the settings on the tab "Appearance".

On the very first start Klarix takes light or dark from your device and the language from your browser. Your later choice applies from then on. Your browser remembers both, so they apply only in this browser.

## 3.5 Notices and announcements

- **Announcement:** An administrator can show a banner above the page, for example for maintenance. With the close symbol you hide it for this session.
- **Maintenance mode:** While it is on, everybody except administrators sees only a page with the administrator's message. With **Try again** you check whether Klarix is reachable again.
- **Server not reachable:** If the server does not answer at all, Klarix shows an "offline" page and tries again by itself.

# 4 Dashboard {#dashboard}

The dashboard is your home page. It shows at a glance how your money is doing.

## 4.1 Choosing the account

At the top you choose which data the dashboard shows ({{fig:dashboard-top}}, number 1). The **account selection** is a bar with one entry per account, in the order in which you added the accounts:

- **One account:** shows only this account. When you open the page for the first time, the account you added first is chosen.
- **All accounts:** shows the sum. This entry is always at the far right, as the last choice.
- **Balance settings:** sets which accounts count towards the total balance ({{fig:dashboard-balance}}). This choice applies only in this browser.
- **Synchronise all** (or **Synchronise** for a single account): fetches new transactions from the bank.

The same account selection is on **Transactions** (chapter {{chapter:transactions}}), in the **Budget planner** (chapter {{chapter:budget}}), on **Savings goals** (chapter {{chapter:goals}}) and on **Loans** (chapter {{chapter:debts}}). Your choice applies on all five pages: if you choose an account on the dashboard and go to the transactions, you see the same account there. Klarix also remembers the choice after a reload and the next time you sign in in this browser. If you have only one account, there is nothing to choose and the bar of accounts does not appear.

![Account selection and key figures of the dashboard](bilder/dashboard-top.png "The account selection at the top and the six key figures below it")

![The balance settings](bilder/dashboard-balance.png "The Balance settings window with one switch per account")

## 4.2 The key figures

Below that are six tiles (number 2). They only show values, they are not buttons:

| Tile | Meaning |
|---|---|
| Balance | The balance the bank last reported, plus pending, upcoming and recurring transactions (see below) |
| Net (month) | Income minus expenses in the current month |
| Income (month) | Everything that came in this month |
| Expenses (month) | Everything that went out this month |
| Savings rate | Which share of your monthly income is left over |
| Total debts | The remaining debt of all loans and how much of it is already repaid |

### The balance in steps

Under the big number of the tile **Balance** there are running balances, just as you know them from your bank's app. Every line contains everything that is in the lines above it, and every line is a balance, not a partial amount:

- **booked:** the balance the bank last reported.
- **incl. pending:** plus the transactions the bank has already marked as pending but not booked yet.
- **incl. upcoming direct debits:** plus the direct debits the bank has announced and that fall due later.
- **incl. recurring:** plus the recurring bookings that are still due this month (section 6.4).

An example with made-up numbers: "booked: 1,250.00 €", below it "incl. pending: 1,180.00 €" and "incl. upcoming direct debits: 1,120.00 €". The big number is always the last balance of the list, so here 1,120.00 €.

A line appears only if there is something for it. If your account has nothing pending, upcoming or recurring, you see the date of the last bank fetch, the account type or the number of included accounts instead. The tile keeps its height when a line is added after a fetch.

## 4.3 Charts

The charts below are called **Analytics** ({{fig:dashboard-charts}}).

1. Choose the **period** (number 1): 1, 3, 6, 9 or 12 months, or **Custom range** with a start and an end date.
2. In the first chart (number 2) you compare income and expenses per month. You can switch the view: **Bars**, **Trend** or **Share**.
3. In the second chart (number 3) you see expenses by category. You can switch between **Bars**, **Rose** and **Donut**.
4. If you move the mouse over a chart, you see the exact amounts.
5. If a category has subcategories, click it. Then you see the breakdown.

![Period and charts](bilder/dashboard-charts.png "The period at the top, the chart Income vs. expenses and the chart Expenses by category")

Klarix remembers your period and the views you chose.

## 4.4 Latest transactions

At the bottom right are the newest bookings of the chosen account ({{fig:dashboard-recent}}). You find all bookings under **Transactions** (chapter {{chapter:transactions}}).

![The latest transactions](bilder/dashboard-recent.png "The list of the latest six bookings with category and amount")

## 4.5 No account yet

If you have not added an account, the dashboard shows a short explanation with the button **Create account** ({{fig:dashboard-empty}}).

![The dashboard without an account](bilder/dashboard-empty.png "The notice card No account yet with the button Create account")

# 5 Accounts and bank connection {#accounts}

On the **Accounts** page you add your bank accounts. Klarix connects to the bank and fetches the transactions. There are no bookings entered by hand: all transactions come directly from the bank.

![The Accounts page](bilder/accounts.png "Two account cards and the tile for adding, numbered 1 to 5")

The page ({{fig:accounts}}) has these parts:

1. **Add account:** starts the setup (section 5.2).
2. **Account card:** shows name, type, the default-account mark and the state of the last fetch. The bin symbol at the top right deletes the account after a confirmation.
3. **Balance:** the balance the bank last reported, including pending transactions. "Pending" are bookings the bank has announced but not yet booked.
4. **Synchronise:** fetches the newest transactions.
5. **Edit:** changes name, type, colour and balance.

## 5.1 What you need beforehand

- Online banking at a German bank that offers **FinTS**.
- Your username and PIN for online banking.
- The IBAN of the account.
- A way to confirm fetches. Many banks require a **TAN** (a one-time number) or a confirmation in their banking app for this.

## 5.2 Adding an account {#bank-setup}

The setup has two steps: **Bank** and **Access**.

1. On the **Accounts** page, click **Add account**.
2. Type the name of your bank into the field **Bank name**. A list of common banks opens ({{fig:bank-step1}}).
3. Choose your bank from the list. Klarix fills in BLZ, BIC and FinTS URL for you.
4. Click **Next**.
5. Enter the username and PIN of your online banking and the IBAN ({{fig:bank-step2}}). Spaces in the IBAN are allowed.
6. If you like, give the account a name and a colour.
7. Click **Add account**.
8. Confirm the fetch when your bank asks for it (section 5.4).

![Choosing the bank](bilder/bank-step1.png "Step 1 Bank with the search field and the list of common banks")

![Entering credentials and IBAN](bilder/bank-step2.png "Step 2 Access with the fields username, PIN, IBAN, account name and colour")

Klarix adds the account and fetches the transactions right away. It stores your username and PIN **encrypted** on your server (chapter {{chapter:privacy}}).

If only the first fetch fails, the account stays added anyway. You can repeat the fetch later on the account card.

### A bank that is not in the list

Klarix ships with a list of common banks. You enter any other bank that offers FinTS yourself ({{fig:bank-manual}}):

1. Type the name of your bank into the field **Bank name** (1).
2. Enter the **BLZ** (2). This is the sort code with 8 digits. With a German IBAN these are digits 5 to 12.
3. Enter the **FinTS URL** (3). This is the internet address under which your bank offers FinTS access. It must start with `https://` and point to a server on the internet.
4. Continue with **Next** as above.

![Entering a bank by hand](bilder/bank-manual.png "The fields Bank name, BLZ and FinTS URL, numbered 1 to 3")

> [!TIP] You find the FinTS URL in your bank's online-banking help, usually on the page "FinTS" or "HBCI PIN/TAN". Klarix does not detect it by itself. The BIC is optional.

> [!NOTE] Klarix connects only to bank servers on the internet. An address that points to your home network or to the Klarix server itself is refused when you add it. This protects the bank connection from misuse. Only the operator can allow a test server in the own network (section 16.6).

While you type, Klarix checks your input and tells you at once what is missing, for example when the IBAN check digits are wrong.

## 5.3 Editing or deleting an account

With **Edit** you change name, type (**Current account**, **Savings account** or **Securities account**), colour and balance ({{fig:account-edit}}). The bank credentials stay as they are. If they are wrong, you delete the connection and add it again.

![Editing an account](bilder/account-edit.png "The Edit account window with name, type, colour, balance and the state of the bank connection")

When you **delete** an account, Klarix removes it with all its transactions and recurring bookings. A linked bank connection is deleted with it if it serves no other account. Your bank itself stays unchanged. This cannot be undone.

## 5.4 Fetching and confirming transactions

1. On the account card, click **Synchronise** (or **Synchronise** on the dashboard and **Sync** on the transactions page).
2. Klarix connects to the bank and fetches the transactions.
3. If the bank asks for a confirmation, the window **Confirmation required** appears ({{fig:sync-tan}}).
4. If you confirm in your bank's banking app, it carries on by itself.
5. If your bank requires a TAN, enter it and click **Confirmed – continue**. Leave the field empty if you only confirmed in the app.

![A fetch waits for your confirmation](bilder/sync-tan.png "The Bank sync window with the hint to confirm the request in the banking app")

If no confirmation arrives within 2 minutes, Klarix stops the fetch and shows an error. If the bank reports that it is still waiting for the approval ("Die Bank wartet noch auf die Freigabe"), you did not confirm the fetch in the app in time. Start the fetch again and confirm it in the app right away. You can try again at once. Klarix does not create bookings twice.

> [!NOTE] Klarix cannot continue a fetch **started from the dashboard or the transactions page** when the bank asks for a TAN. It says so and sends you to the **Accounts** page. There you enter the TAN.

## 5.5 Errors while fetching

If a fetch fails, Klarix shows a message with a text from the bank or from Klarix and an error ID. You can take it over with the **Copy** button.

The headline of the message tells you what is wrong:

| Headline | Meaning |
|---|---|
| Bank server unreachable | The server of the FinTS URL does not accept the connection or cannot be reached in the network. |
| Bank does not respond | The server did not answer within about 10 seconds. |
| Secure connection to the bank failed | The bank's certificate is not accepted or the server does not speak HTTPS. |
| Bank server answered with an HTTP error | There is no FinTS interface at the FinTS URL. The URL is probably wrong. |
| Invalid answer from the bank | The answer is not a FinTS message, often a web page. The URL is probably wrong. |
| Bank rejected the request | The bank names the reason itself, for example a wrong PIN. Its text is in the message. |
| FinTS address not allowed | The name of the address is unknown or the address does not point to a bank server on the internet (see section 5.2). |
| Access data not readable | The operator changed Klarix's key. Add the connection again. |

The message shows only the server name of the bank, never your PIN or the full address. More causes and solutions are in chapter {{chapter:troubleshooting}}.

# 6 Transactions {#transactions}

Here you find all income and expenses from your bank connections.

![The Transactions page](bilder/transactions-list.png "At the top the Sync button, below it the filters and the list of bookings, numbered 1 to 3")

## 6.1 Fetching new bookings

With **Sync** (1 in {{fig:transactions-list}}) you fetch new bookings from all connected banks. The list then updates by itself. Bookings that the bank has not finally booked yet are marked **pending** or **upcoming**.

## 6.2 Searching and filtering

Above the list (2) you narrow down the bookings:

- **Search:** by text, also by the name of the category.
- **Type:** All, Income or Expenses.
- **Months, categories:** you can choose several.
- **Reset:** removes all filters. The account stays chosen.

You choose the **account** not in a filter but in the account selection right above the list (section 4.1). It applies to the list, to the recurring bookings and to the category suggestions. "All accounts" is always at the far right there.

The filters stay when you reload the page.

## 6.3 The list

In the list (3) every row is one booking with date, description, category, type and amount.

- A click on a row shows the **bank details** ({{fig:transactions-detail}}): recipient IBAN, BIC, mandate reference, creditor ID and further references. Not every bank delivers all of them. With the copy symbol you take over a value.
- You change the **category** right in the row. If Klarix has suggested a category, you accept it with one click.
- Klarix learns the category suggestions from your earlier assignments. This happens locally on your server.

![The bank details of a booking](bilder/transactions-detail.png "An unfolded row with recipient IBAN, BIC, mandate reference and creditor ID")

### Editing several bookings at once

1. Tick the boxes on the left of the rows. With the tick in the header row you choose all shown rows.
2. A bar appears with the number of chosen bookings.
3. In the bar, choose a category to assign it to all of them. Or click **Delete**.
4. With **Clear selection** you start again.

> [!WARNING] Bookings that come from a bank connection are locked. You cannot delete them. Klarix skips them and tells you how many there were. A deleted booking cannot be restored.

## 6.4 Recurring bookings

Salary, rent and subscriptions come every month. Klarix can remember them as **recurring**. Then the calendar above the list shows when they are due, and the forecast in the balance includes them.

![The calendar of recurring transactions](bilder/transactions-calendar.png "A month calendar with the days on which salary, rent and subscriptions are due")

This is how you remember a booking as recurring ({{fig:transactions-menu}}):

1. In the row, click the three dots.
2. Choose **Mark as recurring**.
3. If you like, enter a name and a duration ({{fig:transactions-recurring}}): unlimited, a number of months or an end date.
4. Click **Save as recurring**.

![The menu of a booking](bilder/transactions-menu.png "The open menu with the entries Mark as recurring, Add as loan and Show details")

![Saving a booking as recurring](bilder/transactions-recurring.png "The window with name and duration of the recurring booking")

If Klarix notices that a booking has come in the same way several times in a row, it suggests **Recurring?**. You accept or hide the suggestion.

You can fold the calendar in and out, pin it and switch it to a list. With a click on a day you see the entries and can remove one. Removing deletes only the rule. Bookings already made stay.

In the menu of a booking you can also **add it as a loan** (chapter {{chapter:debts}}). The new loan takes over the account of the booking.

# 7 Categories {#categories}

Categories show you where your money goes. The page has three lists that you switch between with the tabs ({{fig:categories}}, number 1): **Categories**, **Payment methods** and **Lenders**.

![The Categories page](bilder/categories.png "The tabs, the list of main categories and on the right the subcategories, numbered 1 to 4")

## 7.1 Categories

- **Main categories** (2) are your top-level categories, for example "Housing". Choose one to see its **subcategories** (4) on the right.
- **New main category** (3) adds a main category. **New subcategory** works the same way.
- Categories marked **Built-in** belong to Klarix. You cannot change or delete them.

This is how you add a category ({{fig:category-dialog}}):

1. Click **New main category** or **New subcategory**.
2. Enter the **name**.
3. If you like, choose a **main category** if the new category should belong under it.
4. Choose a **colour** as a `#RRGGBB` value or with the colour swatch.
5. Choose an **icon**. You can search for a keyword, for example "car". Klarix makes suggestions from the name.
6. Check the **preview** and click **Save**.

![Adding a category](bilder/category-dialog.png "The New category window with name, main category, colour, icon search and preview")

When you delete a category, the bookings stay but then have no category. A category with subcategories can only be deleted once the subcategories are deleted or moved. A budget planned for the category is deleted with it.

## 7.2 Payment methods and lenders

On the other two tabs you manage **payment methods** (for example debit card or credit card) and **lenders** (the creditors of your loans). Like categories they get a name, an icon and a colour ({{fig:categories-payment}}). You choose a lender later when you add a loan.

Every new user gets the default lists of payment methods and lenders exactly once. Whatever you delete stays deleted. This also holds if you delete all entries of a list and the server restarts afterwards. The list then stays empty until you add something yourself.

![The payment methods](bilder/categories-payment.png "The Payment methods tab with three entries and the tile New payment method")

# 8 Budget {#budget}

In the **Budget planner** you set for every month how much you want to spend in a category. Klarix shows you how much of it is already used.

![The budget planner](bilder/budget.png "Three key figures at the top, below them the budget cards with progress bars, numbered 1 to 4")

The page ({{fig:budget}}) shows:

1. **Key figures:** planned budget, actual spending and what is still available.
2. **Add budget:** adds a new budget.
3. **Budget cards:** one per category. The bin deletes the budget, **Edit** changes the amount.
4. **Progress:** The bar shows how much is used. From 80 % it says "Almost full", above 100 % "Exceeded".

Above the key figures is the **account selection** (section 4.1). If you choose an account, only the bookings of this account count towards the actual spending, and the key figure names the account. The planned amounts do not change: a budget belongs to the category and applies to all accounts. "All accounts" adds up all spending.

This is how you add a budget ({{fig:budget-dialog}}):

1. Click **Add budget**.
2. Choose a **category**. Budgets apply to main categories. The spending of their subcategories counts too.
3. Enter the **monthly amount**, for example `250` or `250.50`. Enter only digits and a decimal separator, without thousands separators.
4. Click **Save**.

![Adding a budget](bilder/budget-dialog.png "The New budget window with the category selection and the field Monthly budget")

There is one budget per category and month. If every main category already has one, you change the existing ones with **Edit**.

> [!NOTE] An administrator can switch the budget off for the whole installation (section 14.2). Then the entry is missing from the sidebar.

# 9 Anomalies {#anomalies}

Klarix continuously checks your bookings for anything unusual. Everything is calculated on your server, nothing goes to a cloud service.

![The Anomalies page](bilder/anomalies.png "Three anomalies with kind, description and before-and-after amount")

There are three kinds ({{fig:anomalies}}):

- **Spending outlier upwards:** in a category you spent clearly more this month than usual.
- **Spending outlier downwards:** you spent clearly less than usual.
- **Price increase:** a recurring payment has become more than 10 % more expensive.

Every card names the **kind** (1), describes what stands out and shows the previous amount on the left and the current one on the right (2). For an outlier Klarix needs at least four months of history. If the list is empty, nothing unusual was noticed.

# 10 Savings goals {#goals}

With **savings goals** you follow how far along you are with a wish, for example a holiday or an emergency fund.

![The Savings goals page](bilder/goals.png "Four key figures, three savings goals with progress and the tile New goal")

The page ({{fig:goals}}) shows:

1. **New goal** adds a savings goal.
2. **Key figures:** how much you have saved in total and how far along you are across all goals.
3. **Goal card:** progress, target date and remaining days. **Edit** changes the goal, the bin deletes it.
4. **Deposit:** books an amount to the goal.

This is how you add a goal ({{fig:goal-dialog}}):

1. Click **New goal**.
2. Enter a **name** and the **target amount**.
3. If you like, enter how much you have **already saved** and by when you want to reach the goal (**target date**).
4. If you like, choose an **account (optional)**. The first choice **No account** means the goal belongs to no account.
5. Choose a **symbol** and a **colour**.
6. Click **Create**.

![Adding a savings goal](bilder/goal-dialog.png "The New savings goal window with name, target amount, target date, symbol and colour")

This is how you deposit into a goal ({{fig:goal-deposit}}):

1. On the goal card, click **Deposit**.
2. Enter the **deposit amount**.
3. Click **Deposit**. If this reaches the goal, Klarix books only the missing rest.

![Depositing into a savings goal](bilder/goal-deposit.png "The Deposit window with the note how much is missing to the goal")

Depositing only changes the state of the savings goal. Your account and your bookings are not touched. If you delete a goal, accounts and transactions stay unchanged.

Above the key figures is the **account selection** (section 4.1). If you choose an account, the page shows the goals of this account and the goals without an account. "All accounts" is on the far right and shows all goals. A goal card with an account shows the account name. You change a goal's account with **Edit**. If you delete an account, its goals stay. They then have no account and appear for every account.

# 11 Loans {#debts}

In the **Loan tracker** you record loans and financing. You see remaining debt, interest and repayment progress.

![The Loans page](bilder/debts.png "Four key figures, two loan cards with repayment progress and the tile New loan")

The page ({{fig:debts}}) shows:

1. **New loan** adds a loan.
2. **Key figures:** total remaining debt, monthly burden, number of active loans and average interest rate.
3. **Loan card:** repayment progress, interest, total cost and when the loan is expected to be repaid.
4. **Book payment:** books an instalment or an extra payment.

This is how you add a loan ({{fig:debt-dialog}}):

1. Click **New loan**.
2. Enter a **name**, for example "Car loan". If you like, choose a **lender** (section 7.2).
3. Enter the **original amount** and the **annual interest rate**.
4. Enter the **monthly instalment** and the **start date**. Below, Klarix already shows total repayment, interest and duration.
5. If you like, choose an **account (optional)**. The first choice **No account** means the loan belongs to no account.
6. If you have an introductory rate (for example 0 % for the first months), switch on **Introductory rate** and enter rate and duration.
7. Click **Create**.

![Adding a loan](bilder/debt-dialog.png "The New loan window with name, amounts, interest rate, instalment and start date")

> [!NOTE] If the instalment does not even cover the interest, Klarix tells you that the loan will never be repaid this way.

This is how you book a payment ({{fig:debt-pay}}):

1. On the loan card, click **Book payment**.
2. Enter the **payment amount**. Klarix shows how much of it is interest and how much is repayment.
3. Switch on **Extra payment** if the whole amount should go to the debt.
4. Click **Book payment**.

![Booking a payment on a loan](bilder/debt-pay.png "The Payment window with payment amount, interest part and principal part")

The remaining debt falls by the principal part. If you delete a loan, booked transactions stay but lose their link to this loan.

Above the key figures is the **account selection** (section 4.1). If you choose an account, the page shows the loans of this account and the loans without an account. "All accounts" is on the far right and shows all loans. A loan card with an account shows the account name. You change a loan's account with **Edit**. If you delete an account, its loans stay. They then have no account and appear for every account. If you add a loan from the menu of a booking, it takes over the account of the booking.

# 12 Countdown {#countdown}

The **countdown** is a special page that an administrator can switch on for individual users. It appears right after signing in, before Klarix opens.

![The countdown page](bilder/countdown.png "The countdown with years, months and days, the single values, the selection of entries and the button Continue to the app")

The page ({{fig:countdown}}) shows:

1. **Your countdown:** in years, months and days, how long it is until your date or how long ago it was.
2. **Everything in one unit:** the same time span individually in months, days, hours, minutes, seconds and milliseconds.
3. **Selection:** if there are several entries, you choose here which one you see. The choice stays after a reload.
4. **Continue to the app:** opens Klarix.

How the administrator switches the page on and adds entries is described in section 14.6.

# 13 Settings {#account}

Under **Settings** you set everything that concerns only you. You open the page through the user menu: click your name at the top, then **Settings** (section 3.4).

The page has four **tabs** ({{fig:account}}). A tab is a bar of index cards: you click a name and below it you see the matching part of the page.

![The Settings page](bilder/account.png "The tabs Profile, Appearance, Security and Help and info, and below them the section Name and e-mail")

| Tab | What you set there |
|---|---|
| Profile | Display name and email (section 13.1) |
| Appearance | Light or dark, language, design, dashboard animations and icon style (section 13.2) |
| Security | Password, two-factor authentication, security keys and passkeys (sections 13.3 to 13.5) |
| Help and info | Introduction, handbook, version, what's new and licences (section 13.6) |

This is how every tab is built:

- A tab consists of **sections** that stand one below the other. Each section has a heading with a small symbol.
- In a section every setting has its own row. On the left it says what the setting does. On the right you operate it.
- If a section has changes that you have to save, it has its own **Save** button at the bottom right. It saves only this section. You stay on the tab, and Klarix shows "Saved.".
- The chosen tab is in the address of the browser. If you reload the page, you stay on the same tab.

## 13.1 Profile

The section **Name and e-mail** has three rows:

- **Username:** you sign in with it. You cannot change it.
- **Display name:** how you appear in the top bar and the menu.
- **Email** (optional): the field may stay empty.

Changes apply only after **Save**.

## 13.2 Appearance: light, dark, language, design

The tab **Appearance** has two sections ({{fig:account-appearance}}). They differ in where the setting applies.

**In this browser** takes effect at once, without saving, and applies only in this browser:

- **Light or dark:** the colour scheme. You also switch it with the button at the bottom of the sidebar (section 3.1).
- **Language:** German or English. You also change it in the user menu. Messages from the server, such as error messages, also appear in this language.
- **Design:** **Classic** or **Light**. Classic is the familiar, strong look. Light is calmer and brighter, with soft surfaces and fine lines. The design is independent of whether you chose light or dark.

**In your account** is stored in your account and applies on every device. Changes apply only after **Save**:

- **Dashboard animations:** the switch decides whether the charts appear animated on every visit to the dashboard.
- **Icon style:** chooses the set of symbols Klarix uses for categories (Material Icons, Material Symbols, Lucide, Phosphor or Font Awesome). Every tile shows three sample symbols.

![Setting the appearance](bilder/account-appearance.png "The sections In this browser and In your account with the switches Light and Dark, DE and EN, and Classic and Light")

## 13.3 Security: changing your password

The tab **Security** has three sections: **Change password**, **Two-factor authentication** and **Security keys and passkeys** ({{fig:account-security}}).

![Password and two-factor protection](bilder/account-security.png "The sections Change password and Two-factor authentication on the tab Security")

This is how you change your password:

1. In the section **Change password**, enter your **current password**.
2. Enter the **new password** and repeat it in the third row. You see the rules while you type.
3. Click **Change password**.

Afterwards Klarix ends all other sessions of your account. You stay signed in on this device.

## 13.4 Two-factor authentication

**Two-factor authentication** (2FA) protects your account twice: by your password and by a code that changes every 30 seconds. An **authenticator app** on your phone creates the code, for example Google Authenticator or Authy.

In the row **Status** the section shows whether the protection is **Active** or **Not active**.

This is how you turn it on:

1. In the section **Two-factor authentication**, click **Turn on**.
2. Scan the QR code with your authenticator app. If that does not work, type in the shown key by hand.
3. Enter the 6-digit code from the app.
4. Click **Confirm and activate**.
5. Klarix shows you **recovery codes**. Keep them safe. Each code works exactly once, in case you no longer have access to the app. You see them only this one time.

If you want to switch to another authenticator app, click **Replace** in the row **Authenticator app**. Klarix asks for your password and the current code (section 14.8). The old app keeps working until you have confirmed the new code. Afterwards new recovery codes apply and the old ones expire.

To turn it off, enter your password in the row **Password** and click **Turn off**. If the administrator requires two-factor sign-in, you cannot turn it off.

## 13.5 Security keys and passkeys

A **security key** is a small device (for example a USB stick) that you plug into the computer. A **passkey** is a key that your device manages itself, for example with a fingerprint or face recognition. A key works as a second factor. A passkey replaces password and code completely.

The section **Security keys and passkeys** lists your keys with the date they were created and last used. If you have none yet, it says "No keys yet".

1. In the section, click **Add**.
2. If you like, give the key a name, for example "Laptop".
3. Choose **Add security key** or **Add passkey**.
4. Klarix asks for your password (section 14.8). Enter it and confirm.
5. Confirm in your browser's window with the key or your biometrics.

To remove one, click the bin symbol next to the name and confirm with **Remove** and your password. Afterwards you can no longer sign in with this key.

The password prompt protects you: somebody who only has brief access to an open session cannot add a key of their own to your account.

> [!NOTE] Passkeys and security keys need a connection over **HTTPS** and a real name for the server, not just an IP address. Your browser tells you if this is missing.

## 13.6 Help and info

The tab **Help and info** has three sections: **Help**, **About Klarix** and **Third-party licences**. Chapter {{chapter:about}} describes the last two.

In the section **Help**:

- **Introduction and hints:** with **Restart**, Klarix shows the introduction and the hints of all pages from the beginning again.
- **Manual:** with **Open manual** you open this handbook in a new tab, at the place that fits the settings.

# 14 App administration {#admin}

The **app administration** is visible only to users with the role **Administrator**. Here you set everything that concerns the whole installation. You reach it through the sidebar or the gear at the top right.

![The app administration](bilder/admin-general.png "The tabs of the app administration, the cards Modules and Announcement banner and the Save button, numbered 1 to 4")

The page has six **tabs** ({{fig:admin-general}}, number 1): **Modules and announcement**, **Security**, **System**, **Server**, **Users** and **Activity log**. The chosen tab is in the address. A reload brings you back to the same place.

> [!WARNING] Changes affect all users. That is why Klarix asks for **your password again** before saving and for actions on users (section 14.8).

## 14.1 Users and roles

Klarix knows two roles:

- **User:** uses Klarix with their own data.
- **Administrator:** may in addition use the app administration.

Every person sees only their own accounts, bookings and plans. Not even an administrator reads other people's financial data. There are only a few shared things, such as the categories Klarix ships with.

## 14.2 Modules and announcement

On the tab **Modules and announcement** (numbers 2 and 3) you set:

- **Modules:** you switch **Savings goals**, **Loans** and **Budget** on or off for all users. A switched-off module disappears from the sidebar and is also blocked technically.
- **Announcement banner:** a short notice that all signed-in users see above the page. You choose the **kind** (Info, Warning or Error) and write the **message**, at most 500 characters.

With **Save** (number 4) you apply all changes of the tab.

## 14.3 Security

On the tab **Security** ({{fig:admin-security}}):

- **Password policy:** minimum length (8 to 128 characters), whether an uppercase letter and whether a digit are required. It applies to new passwords.
- **Two-factor authentication is required:** every user must set it up before they may carry on. A passkey or security key counts as well.

![The security settings](bilder/admin-security.png "The cards Password policy and Two-factor authentication")

## 14.4 System: maintenance mode and cache

On the tab **System** ({{fig:admin-system}}):

- **Maintenance mode:** while it is on, only administrators can use Klarix. Everybody else sees your **message**. Sign-in stays open so that you can sign in as an administrator and switch the mode off again.
- **Updates:** here you switch the automatic search for new versions on or off and choose the **update channel** (section 14.5).
- **Database:** shows which database Klarix is currently connected to. Klarix never shows the password. You cannot change the connection here. It is set at start through settings of the server (chapter {{chapter:install}}).
- **Clear cache:** clears remembered security data, the maintenance state, the result of the update check and the read news.

![The system settings](bilder/admin-system.png "The cards Maintenance mode, Updates, Database and Cache")

## 14.5 Updates

Klarix regularly checks whether a new version has been released: 30 seconds after the start and then every 12 hours. For this it only asks `api.github.com`. It sends no data of your installation.

If a new version is available, a notice with the version number appears in the top bar ({{fig:update-dialog}}). A click opens the window **Updates**. It shows the news of the new version, a link to the release page and the steps to update. With **Check for updates** you ask at once.

![The Updates window](bilder/update-dialog.png "The Updates window with installed version, new version, news, the command to update and the image line")

The **update channel** decides which versions you see: **Same as this build**, **Release**, **Beta** or **Nightly**. A release sees only releases. A beta sees releases and betas. A nightly sees all. Klarix never points you to an older version.

Klarix does not install updates itself. The window shows the steps for your platform. Klarix detects it by itself:

- **Unraid:** open the **Docker** tab, choose **Check for Updates** and click **Update** at the container. The container's **Repository** field must be `ghcr.io/sushiflux/klarix:<tag>`. The tag sets the channel: `nightly`, `beta` or `latest` (release).
- **Docker Compose:** run `docker compose pull && docker compose up -d`. The `image:` line in the Compose file must name the same image with the matching tag.
- **Windows:** run the new installer.

You set the channel in the app administration (see above). More about the platforms is in chapter {{chapter:install}}. In isolated networks you switch the search off. Then Klarix makes no connection at all.

## 14.6 Managing users

On the tab **Users** ({{fig:admin-users}}) you see all accounts with role, last sign-in and creation date. You yourself are marked "(you)".

![The user list](bilder/admin-users.png "The list with three users and the symbols for editing, resetting and deleting")

**Adding a new user** ({{fig:admin-user-dialog}}):

1. Click **New user**.
2. Enter **username**, **password** and **display name**. The email address is optional.
3. Choose the **role**.
4. Leave **Change password at first sign-in** switched on. Then the person chooses their own password right away.
5. Click **Create** and enter your password to confirm.

![Adding a user](bilder/admin-user-dialog.png "The New user window with username, password, display name, email, role and switch")

The username may contain letters, digits and the characters `.` `_` `-` `@`. Upper and lower case do not count: "Max" and "max" are the same name.

Names that only look like an existing name also count as the same name. An example is full-width letters ("ｍａｘ" instead of "max"). Klarix refuses such a name as already taken. Klarix saves the name in its normal form, here "max". Klarix also refuses names that mix letters of different scripts and explains why, for example Latin and Cyrillic letters in one name. Such names can look confusingly alike. A name in a single script is allowed, also a purely Cyrillic one.

For every user you can:

- **Edit:** change display name, email and role. You cannot turn the **last administrator** into a user or delete them.
- **Reset password:** the person must choose a new one at the next sign-in. All their sessions end. Klarix also removes all passkeys and security keys of the account. The person sets them up again afterwards.
- **Reset two-factor authentication:** in case someone lost their device. All sessions end. Here too Klarix removes all passkeys and security keys.

Resetting is also meant to take back an account that may have fallen into the wrong hands. So no second way into the account stays open afterwards. The activity log shows that passkeys were removed and how many.
- **Delete:** the user can no longer sign in. You cannot delete your own account.
- **Countdown page:** in the window **Edit user** you switch on **Show countdown after sign-in**. With **Add entry** you add entries with date, time, title and note (chapter {{chapter:countdown}}).

> [!NOTE] When you delete a user, their accounts, transactions and other data stay in the database. The user simply can no longer sign in.

## 14.7 Server and activity log

The tab **Server** ({{fig:admin-server}}) shows how busy the computer is: processor, memory, drives and the database with size and connections. With **Refresh** you read the values again. With the gear on a value you set warning and critical thresholds in percent and give it a name if you like.

![The server](bilder/admin-server.png "Rings for processor, memory and drives and below them the values of the database")

The tab **Activity log** ({{fig:admin-log}}) is the installation's log. It shows time, user, action, affected target, details and IP address. You filter by **category** (sign-in, data, administration, errors) and by **action** and page through the entries.

![The activity log](bilder/admin-log.png "The table with time, user, action, target, details and IP")

Among other things the log records: sign-ins and failed attempts, locks, role changes, password and user actions, passkeys, changed settings (only the names, not the values) and clearing the cache. Klarix offers no way to change or delete entries: the log is only ever appended to.

## 14.8 Confirming your password again

When you save something that affects everybody, or change users, Klarix opens the window **Confirm for your security** ({{fig:stepup}}). The same window appears when you add or remove a passkey or security key for your own account and when you replace the authenticator app. If you have no two-factor sign-in yet, the password is enough.

1. Enter **your password**.
2. If two-factor authentication is on for you, also enter the **code** from the authenticator app. A recovery code works too.
3. Click **Confirm**.

![Confirm for your security](bilder/stepup.png "The window with the password field and the buttons Cancel and Confirm")

The confirmation then applies for 5 minutes. You do not have to enter your change again, Klarix carries it out itself after the confirmation.

# 15 Version, what's new and licences {#about}

This information is under **Settings** on the tab **Help and info** (section 13.6, {{fig:about}}). You reach it through the user menu. Every user sees it.

![The Help and info tab](bilder/about.png "The tab with the sections Help, About Klarix and Third-party licences")

There you find:

- in the section **About Klarix** the **version** of Klarix and the **channel** (Release, Beta or Nightly), the button **Show what's new** and the link **Project on GitHub**, where you can report bugs and wishes,
- in the section **Third-party licences** the **licence list**: every component Klarix is built on, with version, licence and licence text (chapter {{chapter:license}}). The list is folded at first and names only the number of components. With **Show licence list** you unfold it, with **Hide licence list** you fold it again. If you reload the page, it stays unfolded.

## 15.1 What's new

After an update Klarix opens the window **What's new** once ({{fig:whatsnew}}). It shows the changes since your last visit, ordered by area, every line with a label: **New**, **Changed**, **Fixed**, **Security**, **Removed** or **Deprecated**. Administrators also see the block **For admins** with changes that concern only the installation.

![What's new](bilder/whatsnew.png "The What's new window with one version, the areas and the block For admins")

You close the window with **Close**. After that it does not open by itself again. With **Show what's new** under **Settings** on the tab **Help and info** you can call it up at any time.

# 16 Installation and operation {#install}

This chapter is for people who set up Klarix on a server.

## 16.1 What you need

Klarix consists of two parts:

- **Klarix itself:** a program (as a Docker container or as a Windows installer) that serves the web page.
- **A PostgreSQL database:** Klarix stores all data in it. PostgreSQL is a free database program. **PostgreSQL 19** is recommended; **PostgreSQL 18** works as well. The database and its user must exist **before the first start**. Klarix creates the tables itself on start.

> [!WARNING] **Note for administrators who used SQL Server so far:** SQL Server is no longer supported, Klarix runs only with **PostgreSQL**. Move your data to PostgreSQL **before you update**; there is no automatic conversion. If your setup still has `DB_PROVIDER=mssql` or `DB_PROVIDER=sqlserver` (or any other unknown value), Klarix stops at start with a clear message and does not carry on with something else. Remove the `DB_PROVIDER` setting or set it to `postgres`, and enter `DB_HOST`, `DB_USER` and `DB_PASSWORD`.

Once Klarix is running, you reach it in the browser through the server's address and a port, for example `http://192.0.2.10:8080`. The default port is **8080**. Inside the container Klarix always listens on port 80; you choose the port on the server yourself.

## 16.2 Docker

The ready-made image is called `ghcr.io/sushiflux/klarix`. There are three **channels** as tags:

| Tag | Content |
|---|---|
| `latest` | full releases only (default) |
| `beta` | betas and releases |
| `nightly` | nightlies and releases |
| version number, for example `2026.11.12` | exactly this version |

An example with Docker Compose that also starts the database. Replace `<your-long-password>` in both places with the same randomly generated password (for example from `openssl rand -hex 24`); there are deliberately no example values here:

```yaml
services:
  db:
    image: postgres:19
    restart: unless-stopped
    environment:
      POSTGRES_DB: klarix
      POSTGRES_USER: klarix_user
      POSTGRES_PASSWORD: <your-long-password>
    volumes:
      - db-data:/var/lib/postgresql
    healthcheck:
      test: ["CMD-SHELL", "pg_isready -U klarix_user -d klarix"]
      interval: 5s
      retries: 10

  klarix:
    image: ghcr.io/sushiflux/klarix:latest
    restart: unless-stopped
    depends_on:
      db:
        condition: service_healthy
    ports:
      - "8080:80"
    volumes:
      - klarix-data:/data
    environment:
      DB_HOST: db
      DB_PORT: "5432"
      DB_NAME: klarix
      DB_USER: klarix_user
      DB_PASSWORD: <your-long-password>
      ALLOWED_HOSTS: klarix.example.com
      PUID: "1000"
      PGID: "1000"
    security_opt:
      - no-new-privileges:true
    cap_drop: [ALL]
    cap_add: [CHOWN, SETUID, SETGID]
    read_only: true
    tmpfs:
      - /tmp

volumes:
  db-data:
  klarix-data:
```

1. Save the file as `docker-compose.yml` and adjust the values.
2. Start with `docker compose up -d`.
3. Open `http://<server>:8080` and set up the first account with the setup code (section 2.1). `docker compose logs klarix` shows you the code. Look for the line "Ersteinrichtung offen". The log survives a restart. If you recreate the container, it is empty. Then use the file: `docker compose exec -u 99:100 klarix cat /data/setup-code.txt` (with your own values for `PUID` and `PGID` if you changed them).

Good to know:

- The container **never runs as root**. With `PUID` and `PGID` you set the user. The value `0` is refused.
- Everything Klarix writes lives in the volume `/data`: the generated keys (file `klarix_secrets.env`, `fluxo_secrets.env` on installations from the Fluxo era), and the setup code. Klarix does not write the log to a file but to the container's console (`docker compose logs klarix`). Klarix creates the keys itself on the first start. You do not have to enter them anywhere.
- The container's root file system is read-only. This is intended.

## 16.3 Unraid

Unraid is an operating system for home servers. Klarix has a ready-made template for it.

1. In your PostgreSQL database, create a database and a user, for example with `CREATE DATABASE klarix;` and `CREATE USER klarix_user WITH PASSWORD '<password>';` and `GRANT ALL PRIVILEGES ON DATABASE klarix TO klarix_user;`.
2. In Unraid open the **Docker** tab and add the container **Klarix** from the template.
3. Fill in the fields: **Web UI Port** (default 8080), **App Data** (default `/mnt/user/appdata/klarix`) and **Database Host**, **Port**, **Name**, **User** and **Password**.
4. At **Allowed Hosts** enter the name under which you open Klarix (section 16.5). The entry **Trusted Proxies** is only needed when a reverse proxy sits in front.
5. Click **Apply** and open `http://<Unraid-IP>:8080`.
6. Set up the first account with the setup code. You find it in the log: on the **Docker** tab, click Klarix's icon and choose **Logs**. Look for the line "Ersteinrichtung offen". Alternatively it is in `/mnt/user/appdata/klarix/setup-code.txt`. Open the file in the shell of the Unraid server. The container's console cannot read it.

The template already starts the container with the security settings (`PUID` 99 and `PGID` 100, only three privileges, read-only file system). Change them only if you know why.

You install updates in the Docker tab: **Check for Updates**, then **Update**. For betas or nightlies you change the tag in the **Repository** field of the template to `:beta` or `:nightly`.

## 16.4 Windows Server (installer)

For Windows Server there is an **installer**. It sets up Klarix under **IIS**. IIS is the web server of Windows.

1. Download `klarix-setup-<version>-server.exe` from the project's release page. Next to it is a file ending in `.sha256`.
2. Check the file with PowerShell: `(Get-FileHash .\klarix-setup-<version>-server.exe -Algorithm SHA256).Hash.ToLower()`. The result must match the content of the `.sha256` file.
3. Run the file **as administrator**.
4. In the wizard, choose the **installation folder** (default `C:\inetpub\klarix`).
5. Enter the **host name or IP** of the server. The name is entered automatically into the allowed host names (`ALLOWED_HOSTS`).
6. Choose the **port** (default 8080). The installer tests it with a real attempt. If it is taken, it shows you the program using it and suggests a free port.
7. Enter the **PostgreSQL connection**: host, port, database name, user, password.
8. Finish the installation and open `http://<host name>:<port>`.

The installer switches IIS on if needed, downloads the **ASP.NET Core 11 Hosting Bundle** from Microsoft (only with a valid signature) and sets up the website and application pool. For this the server needs an internet connection during installation. It generates the keys randomly and sets permissions: the program folder is read-only, only the folder `klarix-data` and the logs are writable.

Under IIS there is no visible Klarix log. So you find the setup code only in `<installation folder>\klarix-data\setup-code.txt`. The file is not readable for normal users, open it as administrator.

**Update:** run the new installer over the existing installation. Connection, port and keys are kept. Make a backup of the database first (chapter {{chapter:backup}}).

**Uninstall:** Control Panel, Programs, Klarix. Website and application pool are removed. The database and the folder `klarix-data` stay.

> [!NOTE] The installer sets up a website with plain HTTP. The automatic session renewal needs an HTTPS connection. So it is better to run Klarix behind a reverse proxy with HTTPS (section 16.5), otherwise you have to sign in again more often.

## 16.5 Allowed host names and reverse proxy

Two settings protect your installation. Each has a name that you enter on the server.

**ALLOWED_HOSTS: allowed host names**

Klarix answers only to names that you allow. This way nobody can reach your server with a foreign name. Access through `localhost`, `*.localhost` and through any IP address always works.

- If you open Klarix through a name, for example `klarix.example.com`, you **must** enter it in `ALLOWED_HOSTS`. Separate several names with a comma, a semicolon or a space. `*.example.com` allows all subdomains.
- If the name is missing, Klarix answers with the message "Unbekannter Hostname … Der Betreiber muss ihn in ALLOWED_HOSTS eintragen." (German: unknown host name, the operator must enter it in ALLOWED_HOSTS).

**TRUSTED_PROXIES: trusted reverse proxies**

A **reverse proxy** is a program in front of Klarix (for example Nginx Proxy Manager or Caddy) that accepts the traffic, provides HTTPS and passes it on to Klarix. The proxy tells Klarix the visitor's real address and whether the connection was HTTPS. Klarix believes this only from proxies you name.

- Enter the IP address or the network (for example `172.18.0.0/16`) of the proxy in `TRUSTED_PROXIES`.
- Without an entry Klarix ignores this information. Then all visitors count as the same address (this disturbs the limit on sign-in attempts), and **passkeys do not work** because Klarix does not recognise the HTTPS connection. The log then says "X-Forwarded-Header von … ignoriert" (German: header ignored), with the address to enter.
- If no proxy sits in front, leave `TRUSTED_PROXIES` empty.

> [!WARNING] New in this version: behind a reverse proxy you must set `ALLOWED_HOSTS` and `TRUSTED_PROXIES`. An existing installation that you open through a name otherwise shows the message about the unknown host name after the update.

## 16.6 Further settings

You set them as environment variables of the container or, with the Windows installer, in the file `appsettings.Production.json` in the folder `klarix-backend` (afterwards restart the website in the IIS Manager).

| Setting | Meaning |
|---|---|
| `DB_HOST`, `DB_PORT`, `DB_NAME`, `DB_USER`, `DB_PASSWORD` | connection to PostgreSQL |
| `ALLOWED_HOSTS` | allowed host names (section 16.5) |
| `TRUSTED_PROXIES` | trusted reverse proxies (section 16.5) |
| `FINTS_ALLOW_PRIVATE_HOSTS` | Default `false`. With `true` Klarix also allows FinTS addresses in your own network, only for a bank test server or a FinTS gateway at your place. Unspecified, multicast, reserved and cloud metadata addresses stay blocked in every case. An outbound proxy (`HTTPS_PROXY`) is not used for FinTS: Klarix needs direct access to the banks on the internet. |
| `PUID`, `PGID` | user and group the container runs as (default 99 and 100) |
| `Encryption__PreviousKey` | only for a key change: the previous key, so that stored bank credentials are re-encrypted at the next start |
| `UPDATE_REPOSITORY`, `UPDATE_API_BASE` | rarely needed: another project or a mirror for the update search |

Klarix creates its two keys (for sign-in and for encrypting bank data) itself on the first start. They must be at least 32 characters long and must not be a known placeholder. Otherwise Klarix refuses to start.

## 16.7 Updating

1. Back up the database and the data folder (chapter {{chapter:backup}}).
2. **Docker:** `docker compose pull && docker compose up -d`. **Unraid:** in the Docker tab **Check for Updates**, then **Update**. **Windows:** run the new installer.
3. Open Klarix. It creates new database tables by itself. On the first start after an update Klarix re-encrypts stored bank credentials with the current, stronger method.
4. As an administrator you see the block **For admins** under **What's new**. Read it if a setting is needed.

## 16.8 Moving from Fluxo {#from-fluxo}

Klarix used to be called **Fluxo**. Only the name has changed. Your data, accounts, sign-ins and settings stay as they are. This section tells you what you have to do on an existing installation and what you do not.

**For everyone who uses Klarix**

- You do not have to do anything. Sign in as usual. If you left the page open during the update, reload it once.
- Your settings in the browser (light or dark, language, design) are kept.
- Two-factor sign-in keeps working. In your authenticator app the entry is still called "Fluxo". That is only a label, the codes are correct. Newly set up entries are called "Klarix".
- Passkeys and security keys stay valid as long as you open Klarix at the same address (the same host name).

**For everyone who runs Klarix**

1. Back up the database and the data folder first (chapter {{chapter:backup}}).
2. **Do not change the data folder.** Keep the existing folder or volume, even if it still has `fluxo` in its name. Do **not** create a new, empty folder: Klarix would create new keys there, and the stored bank credentials could no longer be read.
3. On older installations the key file in the data folder is called `fluxo_secrets.env`. Klarix keeps using it, never renames it and does not create a second one next to it. New installations use `klarix_secrets.env`.
4. Swap only the **image**: use `ghcr.io/sushiflux/klarix` instead of the previous Fluxo image (section 16.2).
   - **Docker:** change `image:` and start with `docker compose pull && docker compose up -d`. The volume and the `DB_*` values stay.
   - **Unraid:** open the **existing** container for editing and change only the **Repository** field. Leave the path at **App Data** as it is. Do not reinstall Klarix from the template, or you get an empty data folder.
   - **Windows:** run the new installer over the existing installation. It recognises the old folders (`fluxo-backend`, `fluxo-frontend`, `fluxo-data`) and keeps using them. Port and connection stay. The website and application pool in IIS are now called `Klarix`; the installer removes the old website `Fluxo`. The Start menu shortcuts are replaced.
5. Set `DB_NAME` explicitly to the name of your existing database. If `DB_NAME` is not set, Klarix still uses the name `fluxo`.
6. If you have your own log level settings, rename them: `Logging__LogLevel__Fluxo.Api.…` becomes `Logging__LogLevel__Klarix.Api.…`. The old names no longer have any effect.
7. Log lines now start with `[Klarix]` instead of `[Fluxo]`. If you search the log for it, adjust the search.
8. The variables `FLUXO_CHANNEL` and `FLUXO_HEALTH_PORT` are now called `KLARIX_CHANNEL` and `KLARIX_HEALTH_PORT`. Klarix still reads the old names for one version. After that you need the new ones.

> [!NOTE] On the first start after the move, Klarix re-encrypts stored bank credentials with the current method if your version still uses the old one (section 16.7). Going back to the old version afterwards is only possible with the backup from before.

# 17 Backup and restore {#backup}

Klarix stores data in **two places**. Back up **both**, preferably at the same time:

| What | Where | What for |
|---|---|---|
| The **database** | in PostgreSQL | accounts, bookings, budgets, users, settings |
| The **data folder** | with Docker `/data`, on Unraid `/mnt/user/appdata/klarix`, on Windows `klarix-data` (on installations from the Fluxo era `/mnt/user/appdata/fluxo` and `fluxo-data`) | keys and signing keys |

> [!WARNING] Without the encryption key in the data folder Klarix can no longer read the stored bank credentials. You would have to add the bank connections again. So back up the folder together with the database.

## 17.1 Backing up

1. **Database:** create a backup file with the PostgreSQL tool, for example `pg_dump -h <host> -U <user> -d klarix -Fc -f klarix-2026-11-26.dump`.
2. **Data folder:** copy the whole folder (with Docker the volume `klarix-data`).
3. Store both backups on a **different** disk or computer.
4. Repeat this regularly, for example automatically every night.

## 17.2 Restoring

1. Stop Klarix.
2. Restore the database, for example with `pg_restore -h <host> -U <user> -d klarix --clean --if-exists klarix-2026-11-26.dump`.
3. Restore the data folder with the same files.
4. Start Klarix and sign in.

Check your backup now and then by restoring it on a test computer. Only a backup that can be restored helps in an emergency.

# 18 Privacy: what is stored where {#privacy}

Klarix runs on your own server. You decide who can access it.

**On the server, in the database:**

- User accounts with name, display name and (optionally) email address. Klarix never stores passwords in plain text, only as check values that cannot be reversed.
- Your accounts, bookings, categories, budgets, savings goals and loans.
- The **credentials for your bank** (username and PIN). They are encrypted with AES-256-GCM. Klarix keeps the key for this in the data folder, separate from the database.
- The entries of the activity log with time, action and IP address.
- Signed-in sessions, as a check value (hash) of the renewal token.

**In the data folder on the server:** Klarix's keys and, until the setup, the setup code.

**In your browser:** the sign-in (a token), your choice of light or dark, language and design, the account you last chose in the account selection, which hints of the live help you have seen, the state of the sidebar and some views such as the dashboard period. A cookie serves to renew the sign-in. It is invisible to the page's scripts and is sent only to Klarix.

**Who Klarix talks to:**

- **your bank**, when you fetch transactions (directly, via FinTS),
- **api.github.com**, to look for new versions. The request contains no data of your installation. An administrator can switch it off.

Klarix uses no advertising or analytics services and loads no fonts or scripts from foreign servers. The category suggestions and the anomalies are also calculated on your server.

# 19 Troubleshooting and common questions {#troubleshooting}

Every error message from Klarix is fully readable and has an **error ID**. With **Copy** you take it over. An administrator finds the error ID in the server's log with the addition "Fehler-ID" (German for error ID) and the technical reason.

## 19.1 Sign-in and account

**On the first visit I see no account and do not know the setup code.**
With Docker and Unraid the code is in Klarix's log (line "Ersteinrichtung offen") and in the file `setup-code.txt` in the data folder (section 2.1). On Windows Server there is only the file. If the file is missing, restart the server: as long as no account exists, it creates the file again and writes the code to the log again. If the log is empty after you recreated the container, restart it once or read the file.

**Klarix says the setup code is wrong.**
Check that you copied the whole code (8 blocks of 4 characters). Dashes, spaces and upper case do not matter.

**My account is locked.**
After five wrong attempts Klarix waits 15 minutes, then twice as long, 4 hours at most. Wait it out. There is no button to unlock.

**I forgot my password.**
Ask an administrator to reset it (section 14.6). You choose a new one at the next sign-in.

**I am the only administrator and forgot my password.**
Klarix deliberately has no emergency access without a password. So add a second administrator account and set up a passkey or two-factor authentication with recovery codes.

**After signing out, or after a long pause, I see an error.**
Signing out always ends your session, even if the sign-in has already expired. Afterwards you land on the sign-in page.

**Klarix says "Too many requests".**
You triggered a great many actions in a short time. The message says after how many seconds you can try again. Wait that long.

**I lost the device with the authenticator app.**
Use a recovery code. If you have none left, an administrator resets your two-factor authentication (section 14.6).

**I keep being signed out.**
After 8 minutes without input Klarix warns, after 10 minutes it signs you out. If Klarix runs without HTTPS (for example with the Windows installer), the silent renewal of the sign-in cannot work (section 16.4).

## 19.2 Reachability

**I see "Unbekannter Hostname …" (unknown host name).**
The name under which you open Klarix is not in `ALLOWED_HOSTS`. Enter it (section 16.5) and restart Klarix. Through the IP address it always works.

**Behind the reverse proxy passkeys do not work, or all visitors count as the same person.**
The proxy's address is missing in `TRUSTED_PROXIES` (section 16.5).

**Klarix shows "offline" or "maintenance".**
With "offline" the server does not answer. Check whether the container and the database are running. With "maintenance" the maintenance mode is on (section 14.4). Only an administrator can switch it off.

**Klarix does not start and the container exits.**
Read the container's log. Klarix names the reason: for example missing database settings, a data folder that is not writable, `PUID` or `PGID` with the value 0, a key that is too short or a known placeholder, or a database setting that is no longer valid (section 16.1).

## 19.3 Bank and transactions

**The fetch just waits for a confirmation.**
Confirm the request in the banking app or enter the TAN (section 5.4). After 2 minutes without an answer Klarix stops. Try again.

**The bank rejects the fetch.**
Check username, PIN and IBAN. The credentials cannot be changed after adding. Delete the connection and add it again with the right data. Also check the FinTS URL. It must start with `https://` and belong to your bank.

**Klarix says "FinTS address not allowed".**
The name in the FinTS URL cannot be resolved, or it points to an address in your own network or to the server itself. Check the spelling of the URL. If you run a bank test server in your own network, set `FINTS_ALLOW_PRIVATE_HOSTS=true` as the operator (section 16.6).

**Klarix says "Access data not readable".**
The encryption key was changed and the stored bank credentials can no longer be decrypted. Klarix still starts. Delete the affected bank connection and add it again with the credentials. As the operator you can enter the old key temporarily as `Encryption__PreviousKey` (section 16.6).

**Bookings are missing.**
Klarix does not create a booking twice. Fetch the transactions once more. Some banks deliver older transactions only for a limited time.

**I cannot delete a booking.**
Bookings from a bank connection are locked (section 6.3).

## 19.4 Updates

**The update search says the source was not found.**
The project's releases are then not reachable for the search. The message is a notice, not a fault in your installation. Klarix asks again on the next search. In isolated networks you switch the search off (section 14.5).

**After an update with the Windows installer I have to sign in again.**
If the installer replaced an insecure old key with a new one, all users have to sign in once more. This is intended.

# 20 Licence {#license}

Klarix is **source-available**: the source code can be read publicly, but Klarix is not "open source" in the sense of the Open Source Definition. The code is under the **PolyForm Shield License 1.0.0**. The licence comes with Klarix in the project (file `LICENSE`).

In short (a plain summary, **not legal advice**; the licence text decides):

- You may use Klarix free of charge, privately and commercially.
- You may change it for your own use.
- Not allowed is offering a product that competes with Klarix.
- There is no warranty.

The required notices and an additional permission for the bundled library libfintx (LGPL-3.0) are in the file `NOTICE` in the project. The name "Klarix" and the logo are not covered by the code licence. You see the licences of all other components used in Klarix under **Settings** on the tab **Help and info** (chapter {{chapter:about}}).

# 21 Terms {#terms}

| Term | Meaning |
|---|---|
| Administrator | user with the role that may use the app administration |
| Authenticator app | app on your phone that creates a code for sign-in every 30 seconds |
| BIC | international code of a bank (Bank Identifier Code), 8 or 11 characters |
| BLZ | German sort code, 8 digits |
| Docker | program that runs applications in closed "containers" |
| FinTS | interface through which German banks allow programs to access accounts (formerly HBCI) |
| FinTS URL | internet address under which a bank offers FinTS |
| HTTPS | encrypted connection between browser and server |
| IIS | web server of Windows |
| Channel | kind of release: Release (stable), Beta or Nightly (pre-releases) |
| Passkey | key that your device manages and that replaces password and code |
| PostgreSQL | free database program in which Klarix stores all data |
| Reverse proxy | program in front of Klarix that accepts connections and passes them on |
| Setup code | one-time code for the first administrator account |
| TAN | one-time number with which you confirm an operation at the bank |
| Two-factor authentication (2FA) | sign-in with a password and an additional code |
