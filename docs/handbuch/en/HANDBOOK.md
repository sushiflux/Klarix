---
title: Klarix
subtitle: Handbook
tagline: Your household budget on your own computer – as a Windows program, with Docker or on Unraid. How to set up Klarix and use it every day.
version: auto
date: auto
status: Draft for the next release
copyright: © 2026 SushiFlux
lang: en
---

# 1 What Klarix does for you {#start}

Klarix is a **household budget app** that you run yourself. You install it as a **program on a Windows 11 PC** or let it run on a server of your own – for example a small home server (NAS) or a computer in your office. On a server you open it in your browser; the Windows program has its own window.

This is what Klarix can do:

- **Connect your bank directly:** Klarix fetches your transactions itself from your German bank. It uses **FinTS** (an interface through which banks open their accounts to programs). No middleman is involved.
- **Sort your transactions:** Every booking gets a category, for example "Groceries" or "Housing".
- **Plan:** You set monthly budgets, follow savings goals and keep an eye on loans.
- **Analyse:** The dashboard shows your balance, income, expenses and charts.
- **Spot the unusual:** Klarix reports unusually high spending and subscriptions that have become more expensive.
- **Share it with several people:** Every person has their own account with their own data. You can protect it with a password, an authenticator code or a passkey.

Your data stays on your computer or server. Klarix does not send it to third parties (chapter {{chapter:privacy}}).

> [!NOTE] This handbook describes what Klarix can do today. It only names functions that are built.

## 1.1 How to read this handbook

- If you **use** Klarix, read chapters 2 to 15.
- If you **install and run** Klarix, also read chapters 16 to 19.
- This handbook explains technical terms the first time they appear. At the end there is a list of all terms (chapter 21).
- Every page of Klarix has its own chapter. The question mark and the book symbol at the top right of Klarix take you straight there (section 3.3).

# 2 First start and sign-in {#first-start}

## 2.1 Setting up the first administrator account

On the very first visit there is no account yet. Klarix deliberately has no default account like "admin/admin". You set up the first account yourself. It gets the role **Administrator** (chapter {{chapter:admin}}).

So that not everybody who knows the address can create the first account, you need a **setup code** with Docker and Unraid. In the Windows program you need none (section 16.4). This is a code of 32 characters that Klarix writes into its log and into a file on every start as long as no account exists.

1. Open Klarix in your browser, for example at `http://your-server:8080`.
2. Get the code. With Docker and Unraid it is in Klarix's **log** (sections 16.2 and 16.3). The line starts with "Ersteinrichtung offen". Alternatively it is in the file `setup-code.txt` in the data folder. With Docker this is `/data/setup-code.txt`, on Unraid in your App Data folder, for example `/mnt/cache/appdata/klarix/setup-code.txt`.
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
2. The **top bar** at the top: it has help, the manual, info and your user menu.
3. The **content**: here you see and edit your data.

![The layout of Klarix](bilder/layout.png "The dashboard with the sidebar on the left, the top bar at the top and the content")

In the sidebar all pages stand one below the other. Every page has its own entry with a symbol in its own colour. That makes it easy to find in the narrow bar as well:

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
3. **Info (i):** opens the tab "Help and info" in the settings (section 13.6). There you find version, help and licences. For administrators the symbol also shows the state of the updates (see below).
4. **Gear:** administrators only. Leads to the app administration.
5. **Your name:** opens the user menu. Next to it you sign out with the arrow symbol. Signing out always ends your session, even if you have not done anything for a long time.

On small screens Klarix hides the book symbol so that everything fits into the bar. The info symbol stays next to the question mark.

For administrators the info symbol carries a small **mark** when there is something to see about updates ({{fig:topbar-info-mark}}):

1. A **dot**: an update is available.
2. A **ring** with a dot: Klarix is installing an update. The ring fills with the progress. It turns while Klarix restarts.
3. A **warning triangle**: the check or the installation has failed.

![The marks on the info symbol](bilder/topbar-info-mark.png "The info symbol with a dot, with a ring and a dot, and with a warning triangle, numbered 1 to 3")

If the mouse pointer rests on the symbol, a tooltip names the state, for example "Info · Update available". If only the automatic check fails, the symbol shows nothing. Anybody who is not an administrator always sees the plain symbol without a mark.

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

1. Choose the **period** (number 1): 1, 3, 6, 9 or 12 months, or **Custom range** with a start and an end date. It applies to the two charts, not to the latest transactions.
2. In the first chart (number 2), **Income vs. expenses**, choose one of the five views.
3. In the second chart (number 3), **Expenses by category**, choose one of five views as well.
4. If you move the mouse over a chart, you see the exact amounts.

**Income vs. expenses** has these views:

| View | What you see |
|---|---|
| Bars | For each month one bar for income and one for expenses |
| Trend | Income and expenses as two lines over time |
| Difference | What is left in each month: income minus expenses. A plus points up, a minus points down. |
| Saved | The differences added up one after the other, starting from 0 at the beginning of the chosen period |
| Share | How income and expenses of the whole period compare, as a ring |

An example for **Saved** with made-up numbers: the differences of three months are +€200, −€50 and +€100. The chart then shows +€200, +€150 and +€250 one after the other.

> [!NOTE] **Saved** is not your account balance. The view always starts from 0 and counts only what was added or taken away in the chosen period.

**Expenses by category** has these views:

| View | What you see |
|---|---|
| Bars | All categories one below the other, one horizontal bar each |
| Columns | All categories side by side, one upright column each with amount and share |
| Trend | How the expenses of the largest categories change over time, as lines |
| Rose | A round chart: the larger the expense, the further its slice reaches out |
| Donut | The shares of the categories as a ring |

If not all categories fit side by side in **Columns**, you scroll sideways inside the card.

The **Trend** by category shows the eight largest categories of the period. All the others are added up in one line, **Others**. Above the chart is the legend, that is the list of the lines:

1. Click a name in the legend to hide its line. The name is then struck through.
2. Click it again to show the line again.

A trend needs more than one period of time. So choose at least 3 months. With a custom range, Klarix does not split the time of both charts by months but into at most eight sections of equal length.

Every booking counts under its most specific category. An example: three bookings are on **Groceries** and four on its subcategory **Rewe**. Then you see two entries, **Rewe** and **Groceries**. Under a subcategory you see in small print which category it belongs to.

Except in **Trend**, you always see all categories, the largest first. If they do not all fit into the card, you scroll inside the card.

![Period and charts](bilder/dashboard-charts.png "The period at the top, the chart Income vs. expenses and the chart Expenses by category")

Klarix remembers your period and the views you chose.

## 4.4 Latest transactions

Below the first chart are the newest bookings of the chosen account ({{fig:dashboard-recent}}). On narrow screens they are at the very bottom. You find all bookings under **Transactions** (chapter {{chapter:transactions}}).

![The latest transactions](bilder/dashboard-recent.png "The list of the latest bookings with category and amount")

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

The calendar is folded at first. **Show calendar** unfolds it, **Hide calendar** folds it again. A click on the head of the card does the same. With the pin it always stays open, and you can switch it to a list. With a click on a day you see the entries and can remove one. Removing deletes only the rule. Bookings already made stay.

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

Under **Settings** you set everything that concerns only you. You open the page through the user menu: click your name at the top, then **Settings** (section 3.4). You reach the tab **Help and info** directly with the **i** in the top bar.

The page has four **tabs** ({{fig:account}}). A tab is a bar of index cards: you click a name and below it you see the matching part of the page.

![The Settings page](bilder/account.png "The tabs Profile, Appearance, Security and Help and info, and below them the section Name and e-mail")

| Tab | What you set there |
|---|---|
| Profile | Display name and email (section 13.1) |
| Appearance | Light or dark, language, design, dashboard animations and icon style (section 13.2) |
| Security | Password, two-factor authentication, security keys and passkeys (sections 13.3 to 13.5) |
| Help and info | Updates (administrators only), introduction, handbook, version, what's new and licences (section 13.6) |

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
- **Text size:** **Normal**, **Large**, **Very large** or **Huge**. The whole interface grows with it, so buttons, symbols and charts too. The text size comes on top of the scaling of Windows and applies to this device only.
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

> [!NOTE] Passkeys and security keys need a connection over **HTTPS** and a real name for the server, not just an IP address. Your browser tells you if this is missing. There are no passkeys in the Windows program (section 16.4).

## 13.6 Help and info

You reach this tab with the **i** in the top bar (section 3.2) or through the user menu and **Settings**. It has up to four sections: **Updates** (administrators only), **Help**, **About Klarix** and **Third-party licences**. Chapter {{chapter:about}} describes the last two.

In the section **Help**:

- **Introduction and hints:** with **Restart**, Klarix shows the introduction and the hints of all pages from the beginning again.
- **Manual:** with **Open manual** you open this handbook in a new tab, at the place that fits the settings.

### The Updates section (administrators only)

Anybody who is not an administrator does not see this section. It is at the top and shows on a card whether Klarix is up to date. How an update works and what you can set is in section 14.5.

The card has the same size and layout in every state ({{fig:update-slot}}):

1. At the top is the **state**, for example "Klarix is up to date" or "Update available · v2026.11.13".
2. At the right is the main button, if there is something to do: **Details** or **Show progress**.
3. Below it is a line with details, for example when it was last checked, when the new version was released or how the installation goes.
4. At the bottom are the progress bar (empty when nothing runs) and the button **Check for updates**. It searches at once, even if the automatic check is set to "Manual only".
5. Below the card are two links: **Show what's new** opens the news (section 15.1). **Update settings** leads to the app administration (section 14.5).

![The Updates section](bilder/update-slot.png "The card Updates with the state Update available, the button Details, the button Check for updates and the two links below, numbered 1 to 5")

This is what the states mean:

| State on the card | Meaning |
|---|---|
| No update check yet | Klarix has not checked yet. Click **Check for updates**. |
| Klarix is up to date | There is no newer version in your channel. |
| Update available · {version} | A newer version is there. With **Details** you see what is new and can install it. |
| Installing update · step 2 of 5: Backup | An update is running. With **Show progress** you see the steps. |
| Klarix is restarting … | The update is starting the new version. The page reconnects by itself. |
| Updated to {version} | The update is done. |
| Update check failed · {code} | Klarix could not load the list of versions (section 19.4). |
| Update not installed · {code} | The update was stopped. The old version keeps running, its data is unchanged. |
| Update failed · {version} is running again | The update failed. The old version and its data are back. |
| Update failed · action needed | The return to the old version failed too. You have to step in yourself (section 19.4). |
| Update interrupted · nothing reset | The updater was stopped in the middle of the update and deliberately reset nothing when it started again, because Klarix had been changed by hand in the meantime (section 14.5). |

If you install updates by hand (Unraid or Docker Compose without the updater), **Details** opens a window with the steps for your platform. There is no button **Update** there.

# 14 App administration {#admin}

The **app administration** is visible only to users with the role **Administrator**. Here you set everything that concerns the whole installation. You reach it through the sidebar or the gear at the top right.

![The app administration](bilder/admin-general.png "The tabs of the app administration, the cards Modules and Announcement banner and the Save button, numbered 1 to 4")

The page has six **tabs** ({{fig:admin-general}}, number 1): **Modules and announcement**, **Security**, **System**, **Server**, **Users** and **Activity log**. In the Windows program the **Server** tab is called **Program** (section 16.4). The chosen tab is in the address. A reload brings you back to the same place.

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

- **Maintenance mode** (number 1): while it is on, only administrators can use Klarix. Everybody else sees your **message**. Sign-in stays open so that you can sign in as an administrator and switch the mode off again.
- **Updates** (number 2): here you set how often Klarix looks for new versions. You also see the **channel**, the installed version and the kind of installation (section 14.5).
- **Database:** shows in which SQLite file Klarix stores its data (`klarix.db` in the data folder). You cannot change the location here. It follows from the settings of the server (chapter {{chapter:install}}). Size, backups and the button **Back up now** are on the tab **Server** (section 14.7).
- **Clear cache:** clears remembered security data, the maintenance state, the result of the update check and the read news.

![The system settings](bilder/admin-system.png "The cards Maintenance mode, Updates, Database and Cache")

## 14.5 Updates

Klarix looks for new versions by itself and shows you when there is one. How you install it depends on how you run Klarix. With Docker Compose and the updater, one click is enough (section 16.8), and so it is in the Windows program (section 16.4). Otherwise you carry out the steps by hand.

For the search Klarix only asks `api.github.com`. It sends no data of your installation.

### Settings for updates

You find them in the app administration on the tab **System**, in the card **Updates** ({{fig:admin-system}}, number 2).

- **Automatic check:** here you choose when Klarix looks for new versions by itself.
    - **At start and every 12 hours:** Klarix checks 30 seconds after the start and then every 12 hours.
    - **Daily** and **Weekly:** Klarix checks shortly after the start and then when 24 hours or 7 days have passed since the last successful check.
    - **Manual only:** Klarix never checks by itself.

  With **Save** you keep your choice (section 14.8). The button **Check for updates now** always works, also with **Manual only**.
- **Channel:** the channel decides which versions you see. You cannot change it here, because the **image tag** sets it. The card says, for example, "set by the image tag `latest`". The channel Release sees only releases. Beta sees betas and releases. Nightly sees everything. Klarix never points you to an older version. You change the channel by changing the tag (section 16.2). If you switch to a more stable channel, the running version stays until a newer one appears there.
- **Installed version:** the version that is running now.
- **Installation:** how updates are installed on your system. It says "With one click (updater …)", "By hand, the steps are in the update window", "Through the Docker tab of Unraid" or "The program downloads updates itself and installs them with one click" (Windows program, section 16.4). If it says "By hand (the updater is not ready)", the updater runs but does not report itself ready (section 19.4). If it says "By hand: Klarix is not allowed to read the updater's exchange folder …", Klarix and the updater have a different `PUID` or `PGID` (sections 16.8 and 19.4).
- **What's new** opens the news. **Go to the update area** leads to the card in "Help and info" (section 13.6).

In an isolated network you set the check to **Manual only** and do not click **Check for updates**. Then Klarix makes no connection to GitHub. An update by one click still needs access to GitHub and to the image registry.

### Installing an update

This is what you do when a new version is available:

1. Open **Settings** and the tab **Help and info**, for example with the **i** in the top bar.
2. On the card **Updates** click **Details**. The window **Update available** opens ({{fig:update-window}}).
3. Read what is new. The window shows the installed and the new version side by side. With **Show all changes** you also see what versions you skipped brought.
4. How it goes on depends on your installation:
    - **With the updater (Docker Compose):** click **Update** (see below).
    - **By hand:** under **How to update** the window shows the steps for your platform. Every command has a button to copy it.

With **Later** you close the window without changing anything. The window stays open when you reload the page.

![The update window](bilder/update-window.png "The window Update available with the installed and the new version, the news and the buttons Later and Update")

The steps by hand:

- **Unraid:** open the **Docker** tab, choose **Check for Updates** and click **Update** at the container. The container's **Repository** field must be `ghcr.io/sushiflux/klarix:<tag>`. The tag sets the channel: `nightly`, `beta` or `latest` (release).
- **Docker Compose without the updater:** run `docker compose pull && docker compose up -d`. The `image:` line in the Compose file must name the same image with the matching tag. Make a backup first (chapter {{chapter:backup}}).
- **Windows program:** the program downloads updates itself and installs them after your click (section 16.4).

With Docker Compose without the updater the window looks like this ({{fig:update-manual}}). It shows the commands to copy and has no button **Update**:

![The update window without the updater](bilder/update-manual.png "The window with the versions, the news and, under How to update, the command docker compose pull and up and the image line, each with a copy button")

### Update by one click (Docker Compose only)

The requirement is the **updater**, an additional, optional service. You switch it on yourself and should read first what you allow it to do (section 16.8). When it runs, **Installation** says "With one click" and the window has the button **Update**.

1. In the window click **Update**.
2. Klarix asks **Update Klarix now?** ({{fig:update-confirm}}) and describes what happens. Click **Update**, or **Cancel** if you changed your mind.
3. If a bank sync is running, Klarix warns you with the window **Something is running**. An update cancels the sync. Click **Cancel** and wait, or **Update anyway**.
4. Klarix asks for **your password** and, if you use two-factor sign-in, a code (section 14.8).
5. The window now shows the progress ({{fig:update-progress}}). You can close it, the installation goes on. You then see the state on the card.
6. During the backup and the restart Klarix is not reachable for any user. The page reconnects by itself and reloads with the new version.
7. After that the window shows **Update complete** and "Klarix is now on {version}". If there are news for the new version, they open once by themselves (section 15.1).

![The question before the update](bilder/update-confirm.png "The window Update Klarix now with the note about backup and return and the buttons Cancel and Update")

![The update is running](bilder/update-progress.png "The window Installing update with the progress bar and the five steps, the first one is running")

The whole update takes about 1 to 3 minutes. With a very large database it takes longer.

The window shows these five steps:

| Step | What happens |
|---|---|
| Pull image | The updater first checks that everything is in order (see below). Then it downloads the new version. Klarix is still running. |
| Backup | Klarix is stopped so that nothing is written any more. The updater backs up the database into a file in the backup folder. |
| Smart App Control | protection feature of Windows 11 that does not let unknown, unsigned programs start at all (section 16.4) |
| SmartScreen | protection feature of Windows that warns about programs that hardly anyone has downloaded yet (section 16.4) |
| Verify backup | The updater checks the backup: its integrity, the links between the tables, and whether migration history and rows per table match the database. Only a verified backup counts. |
| Restart | The new version starts. It converts the database if needed. |
| Health check | The updater waits until the new version reports healthy and names the right version number. Then it tidies up. |

**What the updater checks before any change.** If it finds a problem, it stops and changes nothing. The window then shows **Update not installed** with an explanation. Among other things it checks:

- Docker is reachable, and the database file `klarix.db` is in Klarix's data folder.
- The requested version is in the list of published versions, belongs to your channel and is **newer** than the running one. Klarix never switches to an older version.
- The backup folder has room for twice the size of the database (database with its write-ahead log). Klarix's data folder has room for a copy of the database plus 10 MB, because a copy is placed there when an update is rolled back.
- The Compose file names a channel tag (`latest` or `nightly`) for Klarix, not a fixed version number.
- The Compose file uses named volumes or absolute paths for Klarix's data, no relative folders such as `./data`. Otherwise the new version would get empty data.
- On a Debian or Ubuntu computer no restart of the computer is pending.

**When the new version does not start.** Klarix then returns to the old version by itself:

1. The updater stops the new version and starts the old image again.
2. It puts the database back to the state before the update, from the verified copy. This always happens once the new version had started, even if it made no changes to the database structure. Klarix also changes a few data at every start, without any conversion.
3. It waits until the old version is healthy again.

The window then shows **Update failed** ({{fig:update-failed}}), and the card says "{version} is running again". The data is at the state before the update. **Whatever you entered in the short time the new version ran is gone.** That time is short: it reaches from the start of the new version to the detection of the error, at most as long as the wait of the health check (default 300 seconds). The database file of the failed version is kept in the data folder as `klarix.db.failed-<timestamp>` for troubleshooting until the next update succeeds.

![The window after a failed update](bilder/update-failed.png "The window Update failed with the error message, the five steps and the two rows of the return")

If the return fails too, Klarix shows **Update failed: action needed**. What you do then is in section 19.4.

**If the updater is stopped during the update.** This happens for example with `docker compose stop updater` or when the computer restarts. The update then stands still. At its next start the updater puts the run in order by itself. What it does depends on how far the update had got:

| The updater was stopped … | What happens at the next start |
|---|---|
| during the preparation or while pulling the image | Klarix and the data had not been changed. The update ends as **Update failed** with the code `updater.interrupted`. |
| while stopping Klarix, during the backup or while verifying the backup | The updater starts the old version again. The database was not touched. It tidies up leftover backup files (section 17.1). The update ends as **Update failed** with the code `updater.interrupted`. Until the updater runs again, Klarix is not reachable. |
| after the new version had started (health check) | If the new version runs healthy, the updater keeps it and completes the update with the normal tidying up. It counts as a successful update. If it does not run healthy, the updater returns completely to the old version and its data, as described above. The update ends as **Update failed** with the code `updater.interrupted`. If the return fails, Klarix shows **Update failed: action needed** (section 19.4). |

**If you changed Klarix by hand in the meantime**, the updater changes **nothing** at its next start. This concerns for example `docker compose pull && docker compose up -d` to another version, or a return to the old version with a recreated container. The updater sees that Klarix is no longer set up the way the update left it. It then swaps or deletes no database. It starts, stops or recreates no container. It changes no image and no tag and deletes no backup. Klarix keeps running as you have set it up now. The update ends as **Update interrupted · nothing reset**, the window is called "Update to {version} interrupted, the updater reset nothing", the code is `updater.recovery_skipped`. The same happens if the new version does not run healthy and the last step of the update is more than one hour old. The database is then not swapped back, because data may have been added since. A restart of the computer or of Docker does not count as a change by hand: it only restarts the containers, and the updater recovers as described above.

What is left and what you do is in the updater's log (`docker compose logs updater`). It lists what is left of the update, for example a file `klarix.db.failed-…` in the data folder, the image tag `klarix-rollback` and backups. For each leftover it gives the command that removes it. You do not have to remove any of it. After that a new update can run.

If the updater is stopped again during this recovery, it starts over at the next start. A newer updater also takes over an update that an older updater left unfinished.

The activity log records **Update requested**, **Update installed**, **Update not installed**, **Update failed, previous version restored** and **Update failed, restore failed** (section 14.7).

**The backup before the update.** The updater puts it into the backup folder (default: the folder `backups` next to the Compose file). The file is called `klarix-<old version>-to-<new version>-<date>-<time>.db`, with a checksum file ending in `.sha256` next to it. It keeps the backups of the last three successful updates and the backup of a failed update until the next success. It never touches other files in this folder. How you restore a backup is in section 17.2.

After a successful update the updater deletes the leftovers of failed versions (files `klarix.db.failed-…`) and the old image. If it is older than the new version itself, it replaces itself with the new one. This does not work everywhere (section 16.8).

> [!WARNING] **Limits of the update by one click.** Read this before you rely on it:
>
> - **Space:** if there is too little space in the backup folder or in Klarix's data folder, the updater stops. The message names the place ("Not enough space in the backup folder" or "Not enough space in Klarix's data folder") and the megabytes needed and free. Make room there and try again. Nothing was changed.
> - **Long conversions:** if the new version needs longer than the wait (default 300 seconds) at start, the updater counts that as a failure and returns. With a very large database, raise `UPDATER_HEALTH_TIMEOUT` (section 16.6).
> - **The updater replacing itself:** this is meant for Docker Engine on Linux. With Docker Desktop and with a project folder on a Windows drive the updater stays old unless you set it up (section 16.8). After an update, run `docker compose pull updater && docker compose up -d updater`.
> - **Podman:** not tested.
> - **Restart of the computer:** the check for a pending restart exists only on Debian and Ubuntu-like computers.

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

Names that only look like an existing name also count as the same name. An example is full-width letters ("ｍａｘ" instead of "max"). Klarix refuses such a name as already taken. Klarix saves the name in its normal form, here "max". The same goes for some letters that Klarix treats as equal when it compares: the dotless i ("ı") and the capital İ count as i and I, the capital sharp s ("ẞ") counts as "ß".

Klarix also refuses names that mix letters of different scripts and explains why, for example Latin and Cyrillic letters in one name. Such names can look confusingly alike. A name in a single script is allowed, also a purely Cyrillic one. Two subtleties apply:

- Digits of other scripts (for example Arabic-Indic digits) count as belonging to the script they come from. The digits 0 to 9 fit every script.
- Rare Latin special letters that look like ordinary letters (for example "ɑ") count as a group of their own. You cannot mix them with ordinary Latin letters.

Invisible filler characters that consist of letters of the Korean script but show nothing are not allowed in names. Klarix then says that the name may contain only letters, digits and `.` `_` `-` `@`.

For every user you can:

- **Edit:** change display name, email and role. You cannot turn the **last administrator** into a user or delete them.
- **Reset password:** the person must choose a new one at the next sign-in. All their sessions end. Klarix also removes all passkeys and security keys of the account. The person sets them up again afterwards.
- **Reset two-factor authentication:** in case someone lost their device. All sessions end. Here too Klarix removes all passkeys and security keys.

Resetting is also meant to take back an account that may have fallen into the wrong hands. So no second way into the account stays open afterwards. The activity log shows that passkeys were removed and how many.
- **Delete:** the user can no longer sign in. You cannot delete your own account.
- **Countdown page:** in the window **Edit user** you switch on **Show countdown after sign-in**. With **Add entry** you add entries with date, time, title and note (chapter {{chapter:countdown}}).

> [!NOTE] When you delete a user, their accounts, transactions and other data stay in the database. The user simply can no longer sign in.

## 14.7 Server and activity log

The tab **Server** ({{fig:admin-server}}) shows how busy the computer is: processor, memory and drives. Below them is the card **Database** (see below). With **Refresh** you read the values again. With the gear on a value you set warning and critical thresholds in percent and give it a name if you like.

![The server](bilder/admin-server.png "Rings for processor, memory and drives and below them the card Database")

The card **Database** shows:

- the **type** (SQLite file), the **location**, the **size** and the **SQLite version**,
- the **write-ahead log (WAL)**: the helper file `klarix.db-wal` into which SQLite writes changes first. Klarix empties it regularly. It belongs to the database,
- the **last backup** with time, file and kind, plus the number of **backups** and their folder (section 17.1),
- the button **Back up now**. With it you can create a verified backup at any time (section 17.1). The result appears directly below the button, an error message with its error ID further down on the card.

In addition notes appear, but only when they apply:

- "The data folder is on …. SQLite needs a local disk, see the manual." (section 19.5),
- "Moved from PostgreSQL on …: … tables, … rows, verified." and, as long as PostgreSQL is unchanged, the note that the PostgreSQL settings are no longer needed (section 16.10),
- a message if the last automatic backup failed.

The tab **Activity log** ({{fig:admin-log}}) is the installation's log. It shows time, user, action, affected target, details and IP address. You filter by **category** (sign-in, data, administration, errors) and by **action** and page through the entries.

![The activity log](bilder/admin-log.png "The table with time, user, action, target, details and IP")

Among other things the log records: sign-ins and failed attempts, locks, role changes, password and user actions, passkeys, changed settings (only the names, not the values), clearing the cache and every update by one click with its result (section 14.5). Klarix offers no way to change or delete entries: the log is only ever appended to.

## 14.8 Confirming your password again

When you save something that affects everybody, or change users, Klarix opens the window **Confirm for your security** ({{fig:stepup}}). The same window appears when you add or remove a passkey or security key for your own account and when you replace the authenticator app. If you have no two-factor sign-in yet, the password is enough.

1. Enter **your password**.
2. If two-factor authentication is on for you, also enter the **code** from the authenticator app. A recovery code works too.
3. Click **Confirm**.

![Confirm for your security](bilder/stepup.png "The window with the password field and the buttons Cancel and Confirm")

The confirmation then applies for 5 minutes. You do not have to enter your change again, Klarix carries it out itself after the confirmation.

# 15 Version, what's new and licences {#about}

This information is under **Settings** on the tab **Help and info** (section 13.6, {{fig:about}}). You reach it with the **i** in the top bar or through the user menu. Every user sees the version, the news and the licences.

![The Help and info tab](bilder/about.png "The tab with the sections Updates, Help, About Klarix and Third-party licences")

There you find:

- in the section **About Klarix** the **version** of Klarix and the **channel** (Release, Beta or Nightly), the button **Show what's new** and the link **Project on GitHub**, where you can report bugs and wishes,
- in the section **Third-party licences** the **licence list**: every component Klarix is built on, with version, licence and licence text (chapter {{chapter:license}}). The list is folded at first and names only the number of components. With **Show licence list** you unfold it, with **Hide licence list** you fold it again. If you reload the page, it stays unfolded.

## 15.1 What's new

After an update Klarix opens the window **What's new** once ({{fig:whatsnew}}), if the new version has news for you. It shows the changes of the version that is running now, ordered by area, every line with a label: **New**, **Changed**, **Fixed**, **Security**, **Removed** or **Deprecated**. Administrators also see the block **For admins** with changes that concern only the installation.

![What's new](bilder/whatsnew.png "The What's new window with one version, the areas and the block For admins")

You close the window with **Close**. After that it does not open by itself again. With **Show what's new** under **Settings** on the tab **Help and info** you can call it up at any time.

The window shows only the running version. If you skipped versions, click **Show all changes**. You then see the history of all versions of your channel, the newest first. Administrators also open the news with **Show what's new** on the card **Updates** (section 13.6).

# 16 Installation and operation {#install}

This chapter is for people who set up Klarix on a Windows PC or on a server.

## 16.1 What you need

Klarix is **one single program**. It needs no database software and no second server. All data is kept in **one file** in Klarix's data folder: `klarix.db`. It is an SQLite file. SQLite is a database that is stored as a single file. Klarix creates the file itself on the first start. You do not have to prepare anything or choose a password for a database.

Klarix runs as a **program on Windows 11** (section 16.4), as a Docker container with Docker Compose (section 16.2) or on Unraid (section 16.3).

> [!WARNING] **The data folder must be on a local drive.** SQLite does not work reliably on network shares (NFS, SMB) or on Unraid's user shares under `/mnt/user`. Klarix then writes a warning to the log and shows it in the app administration on the tab **Server**. On Unraid you therefore use a cache or pool path such as `/mnt/cache/appdata/klarix` (section 16.3). With Docker Compose the volume `klarix_data` is fine.

> [!NOTE] **Coming from a version with PostgreSQL?** Then you do not need PostgreSQL any more after the move. Klarix copies your data into the file `klarix.db` itself on the first start of the new version. What you do for that is in section 16.10.

> [!WARNING] **Note for administrators who used SQL Server so far:** SQL Server is no longer supported. There is no automatic conversion. If your setup still has `DB_PROVIDER=mssql` or `DB_PROVIDER=sqlserver` (or any other unknown value), Klarix stops at start with a clear message. Remove the `DB_PROVIDER` setting. The value `sqlite` is allowed. If you deliberately want to start over with an empty database, also set `KLARIX_NEW_DATABASE=1` once (section 16.6).

Once Klarix is running, you reach it in the browser through the server's address and a port, for example `http://192.0.2.10:8080`. The default port is **8080**. Inside the container Klarix always listens on port 80; you choose the port on the server yourself.

## 16.2 Docker Compose

**Docker** runs programs in closed "containers". **Docker Compose** starts several containers from one shared file. This is the recommended way to run Klarix with Docker. The finished image is called `ghcr.io/sushiflux/klarix`.

The Compose file that comes with Klarix contains:

- **klarix:** the app. It stores everything in the volume `data`, which Docker calls `klarix_data`.
- **updater:** the service for updates by one click. It is **switched off** until you switch it on (section 16.8).

There are two **channels** as tags:

| Tag | Content |
|---|---|
| `latest` | full releases only (default) |
| `nightly` | nightlies and releases |
| Version number, for example `2026.11.12` | exactly this version (no update by one click, see section 16.8) |

**Setting up:**

1. From the project's release page, download the files `klarix-compose.yaml` and `klarix.env.example`. The file of a nightly version already starts in the channel `nightly`, the file of a release in the channel `latest`.
2. Create an empty folder. Save the first file in it as `compose.yaml` and the second as `.env` (with the dot at the start).
3. Start with `docker compose up -d` in the folder with the two files. For a first try you do not need to change anything in `.env`. There is no database password.
4. Open `http://127.0.0.1:8080` on the server and set up the first account with the setup code (section 2.1). `docker compose logs klarix` shows you the code. Look for the line "Ersteinrichtung offen". Klarix writes it again at every start as long as the setup is open. If you cannot find it, for example because the log is cut off, read the file: `docker compose exec -u 1000:1000 klarix cat /data/setup-code.txt` (with your values for `PUID` and `PGID` if you changed them).

> [!WARNING] On this installation **never** run `docker compose down -v` (and never `docker volume rm klarix_data`). The option `-v` deletes the volumes, and your database with them. A plain `docker compose down` removes only the containers. `docker compose up -d` brings them back with all data.

These are the settings in `.env`:

| Setting | Meaning |
|---|---|
| `KLARIX_TAG` | The channel: `latest` or `nightly` (default `latest`). The tag also decides which updates Klarix offers. |
| `KLARIX_BIND` | Address Klarix listens on. Default `127.0.0.1`: this computer only. Then a reverse proxy with HTTPS belongs in front (section 16.5). `0.0.0.0` opens Klarix to the whole network, for example for a trusted home network. |
| `KLARIX_PORT` | Port on the computer (default 8080). Choose another one if it is taken. Inside the container it is always 80. |
| `PUID`, `PGID` | User and group the app and the updater run as (default 1000). `id -u` and `id -g` show your own values. `0` is refused. **The app and the updater must have the same values**, because they share the folder `/update`. Enter them only here, not at a single service in `compose.yaml`. What happens with different values is in section 16.8. |
| `ALLOWED_HOSTS`, `TRUSTED_PROXIES` | Allowed names and reverse proxies (section 16.5). |
| `KLARIX_BACKUP_INTERVAL_HOURS`, `KLARIX_BACKUP_KEEP_RECENT`, `KLARIX_BACKUP_KEEP_DAILY_DAYS` | Klarix's automatic backups (section 17.1): the interval in hours (default 6), the number of newest backups that are kept (20) and the number of days for which the first backup of a day is kept (60). |
| `KLARIX_BACKUP_DIR` | Folder on the computer that receives the backup the updater makes before every update (default `./backups`, so next to the Compose file). It should be a folder on the computer, not a Docker volume (section 17.1). |
| `COMPOSE_PROFILES` | Switches the updater on: `COMPOSE_PROFILES=updater` (section 16.8). |
| `DOCKER_SOCKET` | Path to the Docker socket for the updater (default `/var/run/docker.sock`). With Docker without root rights (rootless) it is `/run/user/<user ID>/docker.sock`, with Docker Desktop `/run/host-services/docker.proxy.sock` (section 16.8). |
| `UPDATER_HEALTH_TIMEOUT` | Seconds the new version has to start after an update (default 300). |

The file `.env` is the **only** source for these settings. Compose reads it at start, and the updater reads it again later. The updater does not see variables from the shell in which you typed `docker compose up`. So put every setting into `.env`.

You enter further settings from section 16.6 (for example `FINTS_ALLOW_PRIVATE_HOSTS`) in `compose.yaml` at the service `klarix` under `environment:`.

Good to know:

- The container **never runs as root**. You set the user with `PUID` and `PGID`. The value `0` is refused.
- Everything Klarix writes is in the volume `data`, which Docker calls `klarix_data`: the database `klarix.db`, the generated keys (file `klarix_secrets.env`, with installations from the Fluxo era `fluxo_secrets.env`), the setup code and the automatic backups in the folder `backups`. Klarix does not write the log to a file but to the container's console (`docker compose logs klarix`). Klarix generates the keys itself on the first start. You do not have to enter them anywhere.
- Only **one** Klarix instance may run per data folder. For that Klarix creates the lock file `klarix.lock`. A second container on the same data folder does not start.
- The container's root file system is read-only. This is intended.
- The data is deliberately in **named volumes** and not in folders such as `./data`. The updater recreates the container from inside its own container. A relative folder would point to the wrong path there, and Klarix would start with empty data. So do not add relative paths to the service `klarix`.
- The backups in the volume do not protect you if the volume itself is lost. Copy them to another place as well (section 17.1).

## 16.3 Unraid

Unraid is an operating system for home servers. Klarix has a ready-made template for it. You need nothing else: no database and no second container.

1. In Unraid open the tab **Docker** and create the container **Klarix** from the template.
2. Fill in the fields: **Web UI Port** (default 8080) and **App Data**.
3. Leave **App Data** at the default `/mnt/cache/appdata/klarix`. If your share `appdata` lives on another pool, use `/mnt/<pool>/appdata/klarix`. `klarix.db`, the keys and the automatic backups (folder `backups`) are kept there. **Why cache or pool:** SQLite needs a local drive. The path `/mnt/user/...` goes through Unraid's merging layer (FUSE) and is not reliable for this, a network share even less.
4. Optional, under the advanced settings: enter a folder for the automatic backups at **Backups**, for example `/mnt/user/backups/klarix` on the array. Then the backups survive the loss of the cache drive. Use a folder only for Klarix. Its content then belongs to the app user. If the field stays empty, the backups are in the folder `backups` of the data folder.
5. Leave the fields **Old PostgreSQL: …** empty. They exist only for the move from an older version (section 16.10).
6. At **Allowed Hosts** enter the name under which you open Klarix (section 16.5). The entry **Trusted Proxies** is needed only if a reverse proxy is in front.
7. Click **Apply** and open `http://<Unraid IP>:8080`.
8. Set up the first account with the setup code. You find it in the log: in the tab **Docker** click the Klarix icon and choose **Logs**. Look for the line "Ersteinrichtung offen". Alternatively it is in `/mnt/cache/appdata/klarix/setup-code.txt` (with another path in **App Data**, there). Open the file in the shell of the Unraid server. The container's console cannot read it.

An **existing installation** keeps its path at **App Data**. Do not change it when you switch an existing container to this version. If the path starts with `/mnt/user/` and the share is on the cache or a pool, Klarix warns in its log. The same folder under `/mnt/cache/…` is then the better path (section 19.5).

The template already starts the container with the security settings (`PUID` 99 and `PGID` 100, only three capabilities, read-only file system). Change them only if you know why.

You install updates in the Docker tab: **Check for Updates**, then **Update**. For nightlies you change the tag in the template's field **Repository** to `:nightly`.

## 16.4 The Windows program {#windows}

Klarix is also available as a **program for Windows 11**. You install it like any other program and start it with a double-click. It has its own window. You need no browser, no Docker and no server.

So you have three ways to run Klarix:

| Way | When it fits |
|---|---|
| **Windows program** (this section) | You want to use Klarix on one Windows 11 PC, alone or with several people on that same PC. |
| **Docker** (section 16.2) | Klarix should run permanently on a computer or server and be reachable in your home network, also from your phone. |
| **Unraid** (section 16.3) | You have an Unraid home server. |

> [!NOTE] The Windows program runs **only on this PC**. Other computers and your phone cannot reach it. If you want to use Klarix from several devices, choose Docker or Unraid. The program has its own data. It does not take over data from a Docker or Unraid installation.

### What you need

- **Windows 11**, 64-bit.
- The Windows component **WebView2 Runtime**. Klarix uses it to show its window. It is part of Windows 11. If it is missing or damaged, Klarix shows the window "The Klarix window cannot be started" with the code `KLX-DESK-WV-01` at start. The button **Open download page** leads to the free installation at Microsoft. Then start Klarix again.
- **No administrator rights.** The program is installed for your Windows account only.
- An internet connection, but only for fetching your bank and for looking for updates.

### Download and install

1. Open the project's release page: `https://github.com/sushiflux/Klarix/releases`.
2. Choose a release. **Release** versions are the stable ones. **Nightly** versions are early versions that show new features sooner and are more likely to have faults.
3. Download the file `Klarix-Setup-<version>.exe`. Next to it is a file ending in `.sha256`.
4. Check the file if you want to be sure it is unchanged. Enter in PowerShell: `(Get-FileHash .\Klarix-Setup-<version>.exe -Algorithm SHA256).Hash.ToLower()`. The result must match the beginning of the `.sha256` file.
5. Start the file with a double-click. Windows will probably warn you now (see below).
6. The setup asks no questions. It installs Klarix and starts it. Afterwards you find a shortcut on the desktop and in the Start menu. Under **Settings**, **Apps**, Klarix is listed with the publisher SushiFlux.

The **channel** (Release or Nightly) is fixed by the setup you installed. You cannot change it in Klarix. The program then looks for updates in this channel only.

### The Windows warning at the first start

Klarix is **not yet digitally signed**. A signature is proof of who a program comes from. It costs money, and for a hobby project there is none yet. So Windows treats the setup like an unknown program:

1. Windows shows a blue window with the heading **Windows protected your PC**. The publisher is shown as "Unknown publisher".
2. Click **More info**.
3. Click **Run anyway**.

The same can happen with every new version. Your browser may also warn when downloading that the file is not commonly downloaded. Keep the file if you got it from the project's release page.

> [!WARNING] On some PCs **Smart App Control** of Windows is switched on. It is active from the start only on a fresh installation of Windows 11. It does not let unsigned programs start at all, and there is no "Run anyway". Whether it is active, you see under **Settings**, **Privacy & security**, **Windows Security**, **App & browser control**. If you do not want to switch it off, run Klarix with Docker or Unraid.

Virus scanners, too, often raise a false alarm for unsigned programs. The checksum from step 4 helps you check the file.

### First start and first account

At the first start Klarix briefly shows "Starting Klarix …". Then the setup page appears ({{fig:desktop-setup}}).

![Setting up the first account in the Windows program](bilder/desktop-setup.png "The setup form with the fields user name, password and repeat password, without a setup code")

1. Enter a **user name**.
2. Enter a **password** and repeat it.
3. Click **Set up and sign in**.

You do not need a **setup code** (section 2.1) in the program. The part built into Klarix can be reached only by the Klarix window itself, not by any other program or website. The first account becomes **administrator**. Everything else is as in chapter 2.

### Signing in and several people

Sign-in and user management work **exactly as with Docker and Unraid**:

- Every person has their own account with their own data. You create more accounts in the app administration (section 14.6).
- You can set up and require two-factor sign-in (sections 13.4 and 14.3).
- Klarix asks for your password again for actions that matter for security (section 14.8).
- After 8 minutes without input Klarix warns, after 10 minutes it signs you out (section 2.4).

If another Windows account on the same PC starts Klarix, it gets its **own** Klarix with its own data and its own users.

### There are no passkeys in the program

**Passkeys and security keys** (section 13.5) are not available in the Windows program. A passkey is tied to an internet name, for example `klarix.example.com`. The program, however, runs under a plain numeric address (`127.0.0.1`). So Klarix switches passkeys off there. The button **Sign in with passkey** is missing in the program. You cannot add a passkey. The authenticator code (section 13.4) works as everywhere.

If an account has **only a passkey or security key** as its second factor and no authenticator app, Klarix does **not** allow the sign-in in the program ({{fig:desktop-passkey}}). With the password alone the account would be less protected than the person set it up to be.

![Sign-in refused in the program because only a passkey is set up](bilder/desktop-passkey.png "The sign-in page with the message Sign-in is not possible in the program and the way to continue")

How to continue:

1. Sign in where passkeys work, for example in the browser on a Docker or Unraid installation.
2. Also set up an authenticator app: click your name at the top right (user menu), choose **Settings**, open the tab **Security** and click **Turn on** in the section **Two-factor authentication** (section 13.4).
3. Or ask an administrator to reset the two-factor sign-in of your account (section 14.6).

If the administrator requires two-factor sign-in for everyone (section 14.3), a passkey does not count in the program. Klarix then leads you to setting up the authenticator app.

**Removing stored passkeys.** As long as an account has a passkey or security key stored, Klarix does not let you turn off the authenticator app in the program. Otherwise the key would be the only second factor left and you could no longer sign in to the program. The message under **Turn off** is shown in full and names the way. Remove the keys first: click your name at the top right, open **Settings**, the tab **Security** and the section **Security keys and passkeys**. In the program this section appears only when keys are stored. It has no button to add one and says in one line that passkeys do not work in the program. Click the bin icon of a key, confirm the question and enter your password if asked (section 14.8). After that you can turn off the authenticator app.

### The window

The top bar of Klarix is also the title bar of the window ({{fig:desktop-titlebar}}). Hold the mouse button on a free spot of the top bar to move the window.

![The window buttons in the top bar](bilder/desktop-titlebar.png "The right part of the top bar with the user menu and the three buttons Minimize, Maximize and Close, numbered 1 to 3")

On the right are three buttons:

1. **Minimize:** puts the window in the taskbar.
2. **Maximize** or **Restore Down:** fills the screen or restores the previous size.
3. **Close:** quits Klarix.

Good to know:

- **Closing quits the program.** No icon stays in the background. Klarix briefly shows "Closing Klarix …" and finishes what is needed. Wait until the window is closed.
- Klarix runs only **once**. If you start it again, Windows brings the open window to the front.
- Klarix remembers size and place of the window. It cannot be made smaller than about 500 pixels in width and height.
- Links to other websites and the **manual** open in your default browser, not in the Klarix window.

### Data, backups and logs

Klarix keeps everything in one folder just for your Windows account: `%LOCALAPPDATA%\SushiFlux\Klarix`. You also reach it by typing `%LOCALAPPDATA%\SushiFlux\Klarix` into the address bar of File Explorer. In Klarix you open the folder with **Open data folder** (see "The Program tab" below).

| What | Used for |
|---|---|
| `klarix.db` (with the helper files `klarix.db-wal` and `klarix.db-shm`) | the database with accounts, transactions, users and settings |
| Folder `backups` | the backups of the database (section 17.1) |
| Folder `keys`, containing `klarix-secrets.dat` | the keys of this installation |
| Folder `logs` | the logs (see below) |
| Folder `webview` | cache of the window |
| `window.json`, `port.json`, `program.json` | size and place of the window, the remembered address and settings such as language and channel |
| `instance-<number>.json` | only while Klarix is running: so that a second start finds the open window and brings it to the front |

**Who can read the folder:** programs that Windows isolates with low rights (for example parts of a browser) cannot read your database, backups, keys and logs; normal programs under your Windows account still can. The window's cache (folder `webview`) is the exception.

**The keys are tied to your Windows account.** Klarix uses them to encrypt your bank PINs. Windows protects the file `klarix-secrets.dat` so that only your Windows account can read it. This protects the PINs if someone copies your folder. It also means: a backup that you bring to another PC or into another Windows account has the accounts and transactions, but you have to enter the bank PINs there again.

**Backups:** in the program Klarix backs up the database by itself just as with Docker (section 17.1). You create one by hand on the **Program** tab (section 14.7). Copy the folder `backups` to another drive now and then.

**Logs:** for every day Klarix writes a file `klarix-<year>-<month>-<day>.log` into the folder `logs`. A file is at most 10 MB large, and Klarix deletes files older than 14 days. Klarix does not write passwords or bank PINs into the log. You open the folder with **Open logs**. The files help you and the project when looking for a fault.

### A data folder of your own somewhere else

Normally you do not need this: Klarix uses the folder above. If you want the data somewhere else, you tell Klarix the folder in an **environment variable**. This is a Windows setting that programs read when they start. It is called `KLARIX_DESKTOP_DATA_DIR`.

**The folder must be Klarix's alone.** If something else is in it, Klarix cannot protect your data from other accounts and programs at all times. So Klarix does not start then. It shows the code `KLX-DESK-DATA-03` and has changed nothing in the folder. This applies in these cases:

| What Klarix finds | What it means |
|---|---|
| Other files or folders | Anything that is not Klarix's, also inside Klarix's subfolders. The files `desktop.ini` and `Thumbs.db`, which File Explorer creates by itself, do not count. |
| A redirection to another place | A junction, a symbolic link (both point to another folder or file) or a placeholder of a cloud storage in the folder. |
| Ownership by another Windows account | The folder or something in it belongs to another account. |
| The top level of a drive | For example `D:\`. Windows keeps files of its own there. |
| Something that cannot be checked | Klarix is not allowed to look at the folder or at an entry. |

The window with the message names the folder, the first thing found and the reason. The standard folder `%LOCALAPPDATA%\SushiFlux\Klarix` is never refused. If you have used a folder that also holds other files, the message appears at the next start. Your data is still there. You only move it.

**How to set up a folder of its own:**

1. Quit Klarix.
2. On a drive of this PC, create a new, empty folder just for Klarix, for example `D:\Klarix-Data`.
3. If another folder already holds data from Klarix, take it with you (see below).
4. Type "environment variables" into the search of the Start menu and open **Edit environment variables for your account**.
5. Create a new variable with the name `KLARIX_DESKTOP_DATA_DIR`. If it already exists, edit it.
6. Enter the full path of the folder as the value and confirm.
7. Start Klarix. If Klarix still names the old folder, sign out of Windows once and sign in again.

**Taking your data with you:** move **everything of Klarix's together** into the new folder:

- all files whose name begins with `klarix.db`,
- the files `klarix-database.json`, `klarix.lock`, `program.json`, `port.json` and `window.json`,
- the folders `keys`, `backups`, `logs` and `webview`.

Files that are not Klarix's stay behind, also those inside these folders. If something belongs to another Windows account, **copy** the files instead of moving them: only the copies belong to your account.

> [!WARNING] Do not forget the folder `keys`. Without it, stored bank PINs can no longer be read. Also stay with the same Windows account, because only that account can open the keys.

> [!NOTE] Do not put anything of your own into this folder later, or Klarix will not start the next time. Do not use a folder under `%LOCALAPPDATA%\Klarix`: the program is installed there, and uninstalling deletes that folder. A data folder of your own on a local drive can afterwards be opened only by your account, Windows itself and the administrators. On network drives and drives with FAT or exFAT, Klarix cannot protect it.

### Start with Windows

Klarix can start by itself when you sign in to Windows. It then starts **minimised in the taskbar**. The switch is **off** by default.

1. Open the **app administration** and the **Program** tab (administrators only).
2. In the card **Start**, switch on **Start with Windows**.

If Windows itself switched the entry off (in the Windows settings under **Apps**, **Startup**), Klarix shows the switch as off and the note "Switched off in the Windows settings under Startup.". Click **Open Windows settings** and switch Klarix on there. Klarix is not allowed to do that for you. When uninstalling, Klarix removes the entry.

### Updates in the program

The program looks for new versions **by itself**, downloads them in the background and installs them when you want. There are only two channels: **Release** and **Nightly**. The channel is fixed by the setup (see above). Klarix never installs an **older** version, and it never installs a downloaded update by itself.

This is how it works:

1. **Search:** Klarix searches shortly after the start, as soon as the window is visible. After that it searches as you chose, the same as with Docker and Unraid: with **At start and every 12 hours** that is every 12 hours while the program runs. While an update downloads or installs, Klarix does not search. On the **Program** tab, card **Updates**, you choose under **Automatic check** how often Klarix searches, and click **Check for updates now** when needed (section 14.5).
2. **Download:** If Klarix finds a newer version, it downloads it right away. You keep working. The info icon in the top bar shows "Downloading update" with the progress in percent.
3. **Check:** After the download Klarix checks the file with a checksum (SHA-256). If it fails the check, Klarix discards it.
4. **Ready:** The info icon shows "Update ready". Click **Details**. The window **Update ready** opens ({{fig:desktop-update-ready}}).

![The update is ready](bilder/desktop-update-ready.png "The window Update ready with the installed and the new version, what is new and the buttons Later, Install on exit and Restart now")

In the window you choose:

- **Restart now:** Klarix closes, installs the new version and starts again.
- **Install on exit:** Klarix notes the update and installs it the next time you close Klarix. Until then everything works as usual. With **Cancel scheduling** you take it back. If you do not close Klarix yourself, but Windows shuts down or the program is ended in Task Manager, Klarix installs nothing. The note only holds while Klarix is running. After a restart Klarix finds the update again.
- **Later:** closes the window. Nothing changes.

Before installing, Klarix asks for **your password** ({{fig:desktop-update-password}}), and if you use two-factor sign-in, for the code as well (section 14.8). This applies to **Restart now** and to **Install on exit**, also for cancelling.

![Password before the restart](bilder/desktop-update-password.png "The window Confirm for your security with the password field and the buttons Cancel and Confirm")

**Is something still running?** A restart cancels running work. If you have typed something into a form that is not saved yet, or a bank query is running, Klarix says so in the window **Restart now?** ({{fig:desktop-update-running}}). You have three choices: **Install on exit**, **Cancel** or **Discard and restart**. You simply fetch a cancelled bank query again afterwards (section 5.4).

![The restart would cancel something](bilder/desktop-update-running.png "The window Restart now with the note about a running bank query and the buttons Install on exit, Cancel and Discard and restart")

**The backup before the update:** Before installing, Klarix creates a backup of the database. It is in the folder `backups\manual`, and its name contains `before-update`. If the backup fails, Klarix installs **nothing** and reports "No backup could be created before the update. Nothing was installed."

**If an update does not work,** the window shows a message with an error ID ({{fig:desktop-update-failed}}). The installed version keeps running unchanged.

![Downloading the update failed](bilder/desktop-update-failed.png "The window Update download failed with the error message, the technical details and the button Try again")

| Message | What you do |
|---|---|
| "The update … could not be downloaded" | Usually the internet connection is missing. Click **Try again**. The technical details give the reason. |
| "The downloaded update … fails the check" | The file was damaged during the download. Klarix does not use it. Click **Try again**. |
| "There is no package for the Windows program for the update …" | The release contains no setup for the program. Wait for the next version. |
| "The update … is not newer than the installed version" | Klarix never installs an older version. You need not do anything. |
| "No backup could be created before the update" | Check whether the drive has free space and try again. |
| "The program could not start the update" | The installed version stays. Try again. If that does not help, give the project the error ID. |

If an update is already ready and an **even newer** version cannot be downloaded, the ready update is kept. The window then says that the newer version could not be downloaded.

A program that was **not installed with the setup** (for example a folder unpacked by hand) cannot update itself. Klarix says so on the card **Updates**.

### The Program tab

In the Windows program the app administration has the tab **Program** instead of **Server** ({{fig:desktop-program}}). It is for administrators only. The tabs **Modules and announcement**, **Security**, **System**, **Users** and **Activity log** are as with Docker and Unraid.

![The Program tab](bilder/desktop-program.png "The cards Updates, Start and Data on the Program tab, numbered 1 to 3")

The tab has these cards:

1. **Updates:** automatic check, channel, installed version and the buttons **Check for updates now** and **What’s new**. The channel is fixed by the installation.
2. **Start:** the switch **Start with Windows** (see above).
3. **Data:** the **data folder** and the **log folder** with the button **Copy**, and the buttons **Open data folder** and **Open logs**. Below, it says that the folder is kept when you uninstall.

Below follow the cards **Database** and **System resources**, as on the **Server** tab with Docker (section 14.7).

### Error messages of the program

If Klarix cannot start or something fails, it shows its own window with a **code** and an explanation. With **Copy** you take the whole message. You unfold the technical details. Depending on the error, the window has a button such as **Open download page**, **Open data folder** or **Open logs**.

| Code | What it means | What you do |
|---|---|---|
| `KLX-DESK-WV-01` | The Windows component WebView2 Runtime is missing or damaged. | Install it via **Open download page** and start Klarix again. |
| `KLX-DESK-START-01` | The background service of Klarix did not come up (database, port or keys). | Open the newest log file with **Open logs**. The cause is in it. |
| `KLX-DESK-START-02` | The background service is running, but the interface did not load or did not report in. | Start Klarix again. If that does not help, give the project the code and the technical details. |
| `KLX-DESK-DATA-01` | The data folder cannot be written to (permissions, full drive or locked by another program). | Check the folder with **Open data folder** and the free space. Start Klarix again. |
| `KLX-DESK-DATA-03` | "Klarix cannot use this data folder": the folder named in `KLARIX_DESKTOP_DATA_DIR` is not Klarix's alone. Klarix was not started and has changed nothing. | Create an empty folder of its own and move your data there (section 16.4, "A data folder of your own somewhere else"). The window shows the steps as well. |
| `KLX-DESK-DATA-02` | The key file `klarix-secrets.dat` is damaged or belongs to another Windows account. Klarix does not overwrite it, so that the stored bank PINs are not lost. | Sign in with the original Windows account. If it no longer exists: back up the file, delete it and enter the bank PINs again. |
| `KLX-DESK-RUN-01` | The background service of Klarix stopped unexpectedly (title "The Klarix background service stopped unexpectedly"). | Start Klarix again. The cause is in the log. |
| `KLX-DESK-RUN-02` | The browser part of the window (WebView2) failed. | Start Klarix again. |
| `KLX-DESK-UPD-01` | The prepared update could not be started. | The installed version stays and keeps running. Try the update again later. |
| `KLX-DESK-UI-01` | An unexpected error occurred in the window. | Copy the message before you carry on. Give it to the project. |

If Klarix no longer answers in the window, it shows the page "Klarix not responding" and keeps checking by itself. Start Klarix again if the page does not go away.

### Uninstalling

1. Quit Klarix.
2. Open **Settings**, **Apps**, **Installed apps**.
3. At **Klarix**, choose the three dots and **Uninstall**.

Windows removes the program, the shortcuts and the startup entry. Your **data is kept**: the folder `%LOCALAPPDATA%\SushiFlux\Klarix` is not touched. If you install Klarix again later, you keep working with the same data, as long as you use the same Windows account.

If you want to **delete everything**, including accounts, transactions and keys, delete the folder `%LOCALAPPDATA%\SushiFlux\Klarix` yourself after uninstalling. This cannot be undone.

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

You set them as environment variables of the container (with Docker Compose in `compose.yaml` at the service `klarix` under `environment:`, section 16.2).

| Setting | Meaning |
|---|---|
| `DB_HOST`, `DB_PORT`, `DB_NAME`, `DB_USER`, `DB_PASSWORD` | Only for the one-time move from a version with PostgreSQL (section 16.10). Leave empty for a new installation. Remove them after the move. Instead of `DB_PASSWORD`, `DB_PASSWORD_FILE` also works, the path to a file with the password. |
| `DB_PROVIDER` | Not needed any more. Remove the setting. `sqlite` is allowed, `postgres` and `postgresql` are ignored by Klarix with a note in the log. Any other value, also `mssql` and `sqlserver`, stops the start. |
| `BACKUP_PATH` | Folder for the automatic backups. The default is the folder `backups` in the data folder. In the Docker image Klarix sets the setting itself if a folder is mounted at `/backups`. The field **Backups** of the Unraid template does this (section 17.1). |
| `BACKUP_INTERVAL_HOURS`, `BACKUP_KEEP_RECENT`, `BACKUP_KEEP_DAILY_DAYS` | Interval of the automatic backups in hours (default 6), number of newest backups (20) and days for which the first backup of a day is kept (60). Whole numbers from 1 are allowed. With an invalid value Klarix writes a warning to the log and uses the default. With Docker Compose you set them in `.env` with the prefix `KLARIX_` (section 16.2). |
| `KLARIX_POSTGRES_REIMPORT` | Only after a move from PostgreSQL: a new value, best today's date, takes the data from PostgreSQL once more (section 16.10). |
| `KLARIX_NEW_DATABASE` | `1` allows starting once with an empty database in a data folder where an earlier installation was. Remove the setting again after the start (section 16.10). |
| `ALLOWED_HOSTS` | allowed host names (section 16.5) |
| `TRUSTED_PROXIES` | trusted reverse proxies (section 16.5) |
| `FINTS_ALLOW_PRIVATE_HOSTS` | Default `false`. With `true` Klarix also allows FinTS addresses in your own network, only for a bank test server or a FinTS gateway at your place. Unspecified, multicast, reserved and cloud metadata addresses stay blocked in every case. An outbound proxy (`HTTPS_PROXY`) is not used for FinTS: Klarix needs direct access to the banks on the internet. |
| `PUID`, `PGID` | user and group the container runs as (default 99 and 100, in the Compose file 1000) |
| `Encryption__PreviousKey` | only for a key change: the previous key, so that stored bank credentials are re-encrypted at the next start |
| `UPDATE_REPOSITORY`, `UPDATE_API_BASE` | rarely needed: another project or a mirror for the update search |
| `UPDATER_HEALTH_TIMEOUT` | only with the updater, in `.env`: seconds the new version has to start after an update (default 300). Raise it for a very large database (section 14.5). |
| `KLARIX_UPDATE_SOURCE_ALLOW_HTTP` | only for the project's tests. Never set it: it allows an unsecured source for updates. |

Klarix creates its two keys (for sign-in and for encrypting bank data) itself on the first start. They must be at least 32 characters long and must not be a known placeholder. Otherwise Klarix refuses to start.

## 16.7 Updating

How Klarix finds and shows new versions is in section 14.5. This is how you install them:

| Installation | How you update |
|---|---|
| Docker Compose **with the updater** | One click on **Update** in the update window. Klarix backs up the database first and returns by itself on an error (section 14.5). |
| Docker Compose **without the updater** | `docker compose pull && docker compose up -d`. Klarix backs up the database itself before an update (chapter {{chapter:backup}}). You create a backup of your own beforehand with **Back up now**. |
| Unraid | In the Docker tab **Check for Updates**, then **Update**. |
| Windows program | The program downloads updates itself. You install them with one click (section 16.4). |

After every update:

1. Open Klarix. It backs up the database and creates new database tables by itself. On the first start after an update Klarix re-encrypts stored bank credentials with the current, stronger method.
2. As an administrator you see the block **For admins** under **What's new**. Read it if a setting is needed.

Nothing has changed on Unraid: Klarix shows you the steps there but installs nothing itself.

If you come from a version that used PostgreSQL, follow section 16.10. The first update to this version moves your data into the file `klarix.db`.

## 16.8 Setting up updates by one click (Docker Compose) {#updater}

With the **updater** you install new versions with one click in Klarix. It is a container of its own next to Klarix and **optional**. Without it everything stays as it was: Klarix shows that a new version is there, and the commands to update.

> [!WARNING] **What you allow the updater.** The updater controls Docker on your computer. For that it gets the **Docker socket**, the interface through which programs give Docker commands. Whoever can create containers through it has root rights on the computer, that is, all rights. So switch the updater on only on a computer where you accept that. Updates by hand always stay possible.

This is what the updater does, and what it never does:

- It has **no port** and cannot be reached from the network. It accepts a single input: a file that Klarix puts in the shared folder `/update`. It contains a version number.
- It does not trust this file blindly. It looks the version up itself in the official list of releases. It installs only a **newer** version of your channel, **never an older one**.
- Klarix itself gets **no** Docker rights. A user cannot give the updater commands, only start this one update.
- The updater does not run as root, with a read-only file system and only four rights (CHOWN, SETUID, SETGID and KILL). Only the small start process of the container needs the right KILL, so that the updater shuts down in an orderly way when the container is stopped. The updater's program itself runs without any special rights.
- Only an administrator can start an update, and must confirm the password (section 14.5).
- For the database file it briefly starts a **helper container** from its own image. The helper has no network, a read-only file system and no special rights. It backs up, checks and restores the file, nothing more.

**Switching it on:**

1. Open `.env` in the folder with the Compose file.
2. In the line `# COMPOSE_PROFILES=updater` remove the `#` at the start.
3. Start with `docker compose up -d`. Compose downloads the image `ghcr.io/sushiflux/klarix-updater` and starts the service `updater`.
4. Check with `docker compose ps` that the service `updater` runs and is "healthy".
5. In Klarix open **App administration**, **System**, card **Updates**. Under **Installation** it must say "With one click (updater …)". After the start this takes up to 90 seconds.

The updater's image must be retrievable without signing in. If Docker reports a missing permission when downloading, you stay with updates by hand.

**Switching it off:** put the `#` back in front in `.env` and run `docker compose stop updater`. Do not stop the updater while an update is running: the update then stands still, and the updater puts it in order at its next start (section 14.5); if Klarix had just been stopped, it is not reachable until then.

Important for operation:

- **Everything in `.env`:** the updater calls Compose itself. It sees only the settings in `.env` and in `compose.yaml`, no variables from your shell. So put `COMPOSE_PROFILES=updater` and every other setting there, too.
- **Space:** the backup before the update needs twice the database size in the backup folder (database with its write-ahead log). In Klarix's data folder the updater needs room for a copy of the database plus 10 MB, because a copy is placed there when an update is rolled back. If there is not enough room, the updater stops without changing anything.
- **Fixed version number:** if the service `klarix` has a tag with a version number, the updater refuses the update. Use `latest`, `beta` or `nightly` (`KLARIX_TAG` in `.env`).
- **Same PUID and PGID:** Klarix and the updater must run with the same values. The supplied Compose file takes care of that by itself. More below.
- **Old updater:** if Klarix reports that the updater speaks a different protocol, update it by hand with `docker compose pull updater && docker compose up -d updater`.
- **Self-replacement:** an older updater replaces itself after an update. This does not work everywhere. More below.
- **Docker without root rights (rootless):** enter the path of the socket at `DOCKER_SOCKET` (section 16.2).
- **Test switch:** the setting `KLARIX_UPDATE_SOURCE_ALLOW_HTTP` is only for the project's tests. Never set it. It allows an unsecured source for updates.
- **Not tested:** Podman.

### Same PUID and PGID

Klarix and the updater both read and write the folder `/update`. So the same values for `PUID` and `PGID` must apply to both. With the supplied Compose file they do, because both services read the values from `.env`. It only goes wrong if you enter values of your own at one service in `compose.yaml`.

This is how you recognise different values:

- The updater does not start. Klarix hands the folder to its own user at every start, and the updater never takes it over from Klarix. The updater's log (`docker compose logs updater`) says: "Der Ordner '/update' gehört …, der Updater läuft aber als …" (the log lines are in German). Docker restarts the service again and again.
- In the app administration **Installation** says "By hand, the steps are in the update window".
- If Klarix itself cannot read the folder because it belongs to another user, it says instead "By hand: Klarix is not allowed to read the updater's exchange folder (check PUID and PGID in the .env file, see the update window)". The update window then shows a hint with the command `docker compose up -d` to copy ({{fig:update-denied}}). Klarix's log holds the warning "Klarix und der Updater müssen mit derselben PUID und PGID laufen".

![Hint for a different PUID or PGID](bilder/update-denied.png "The section How to update in the update window with the commands to copy and the hint that Klarix is not allowed to read the updater's exchange folder")

This is how you fix it:

1. Enter `PUID` and `PGID` only in `.env`, at no single service in `compose.yaml`.
2. Run `docker compose up -d`. This recreates both services. Klarix hands the folder to its user at start, and the updater then starts by itself.
3. If that does not help, hand the folder over once by hand. `docker volume ls` shows the name of the volume. With the supplied Compose file it is `klarix_update`. Insert your values for `PUID` and `PGID`:

    ```bash
    docker run --rm -v klarix_update:/update alpine chown -R 1000:1000 /update
    ```

### The updater replaces itself

After a successful update an older updater replaces itself with the new version. For that it briefly starts a helper container. Its result is then in the updater's log (`docker compose logs updater`). A failure there leaves the update of Klarix untouched.

This is meant for Docker Engine on Linux. In these cases the updater skips the self-replacement and stays old:

- **Docker Desktop:** `DOCKER_SOCKET` in `.env` must be `/run/host-services/docker.proxy.sock` (section 16.2). With the default value the updater skips the self-replacement.
- **Project folder on a Windows drive:** if the folder with the Compose file is on a Windows drive with a letter, for example `C:`, the updater skips the self-replacement.
- **Special characters in the path:** the path of the project folder may contain only letters, digits and the characters `.` `_` `@` `+` `-`, no spaces.

The log then says "Selbstaktualisierung übersprungen" with the reason. In this case update the updater by hand:

```bash
docker compose pull updater && docker compose up -d updater
```

What happens during the update and what limits there are is in section 14.5. What you do on an error is in section 19.4.

## 16.9 Moving from Fluxo {#from-fluxo}

Klarix used to be called **Fluxo**. Only the name has changed. Your data, accounts, sign-ins and settings stay as they are. This section tells you what you have to do on an existing installation and what you do not.

**For everyone who uses Klarix**

- You do not have to do anything. Sign in as usual. If you left the page open during the update, reload it once.
- Your settings in the browser (light or dark, language, design) are kept.
- Two-factor sign-in keeps working. In your authenticator app the entry is still called "Fluxo". That is only a label, the codes are correct. Newly set up entries are called "Klarix".
- Passkeys and security keys stay valid as long as you open Klarix at the same address (the same host name).

**For everyone who runs Klarix**

1. Back up the PostgreSQL database (for example with `pg_dump`) and the data folder first (chapter {{chapter:backup}}).
2. **Do not change the data folder.** Keep the existing folder or volume, even if it still has `fluxo` in its name. Do **not** create a new, empty folder: Klarix would create new keys there, and the stored bank credentials could no longer be read.
3. On older installations the key file in the data folder is called `fluxo_secrets.env`. Klarix keeps using it, never renames it and does not create a second one next to it. New installations use `klarix_secrets.env`.
4. Swap only the **image**: use `ghcr.io/sushiflux/klarix` instead of the previous Fluxo image (section 16.2).
   - **Docker:** change `image:` and start with `docker compose pull && docker compose up -d`. The volume and the `DB_*` values stay. On the first start Klarix copies the data from PostgreSQL into the file `klarix.db` (section 16.10).
   - **Unraid:** open the **existing** container for editing and change only the **Repository** field. Leave the path at **App Data** as it is. Do not reinstall Klarix from the template, or you get an empty data folder.
   - **Windows:** The earlier installer for Windows Server no longer exists. The Windows program (section 16.4) does not take over data from an earlier installation.
5. Set `DB_NAME` explicitly to the name of your existing database. If `DB_NAME` is not set or empty, Klarix still uses the name `fluxo`.
6. If you have your own log level settings, rename them: `Logging__LogLevel__Fluxo.Api.…` becomes `Logging__LogLevel__Klarix.Api.…`. The old names no longer have any effect.
7. Log lines now start with `[Klarix]` instead of `[Fluxo]`. If you search the log for it, adjust the search.
8. The variables `FLUXO_CHANNEL` and `FLUXO_HEALTH_PORT` are now called `KLARIX_CHANNEL` and `KLARIX_HEALTH_PORT`. Klarix still reads the old names for one version. After that you need the new ones.

> [!NOTE] On the first start after the move, Klarix re-encrypts stored bank credentials with the current method if your version still uses the old one (section 16.7). Going back to the old version afterwards is only possible with the backup from before.

## 16.10 Moving from PostgreSQL {#from-postgres}

Earlier versions of Klarix stored their data in a **PostgreSQL** database. That is a database program that runs as a service of its own. This version does not need it any more. If you have such an installation, **Klarix copies your data itself on the first start of the new version** into the file `klarix.db`. You do not have to export anything or copy anything by hand. If you install Klarix new, skip this section.

### What Klarix does

- Klarix **reads** the PostgreSQL database and copies all tables into a temporary file. The PostgreSQL database is **never emptied and never deleted**.
- There is one exception: if the PostgreSQL database is still at an older state, Klarix first brings its table structure up to date. That is what a start of the old version would have done. It does not change your data.
- Then Klarix **checks** the copy. For every table it compares the number of rows and a checksum, that is a fingerprint calculated from the content, on both sides. The integrity check of SQLite runs as well.
- **Only when everything matches** does the temporary file become `klarix.db`. If something does not match, Klarix stops. No `klarix.db` is created then, and the next start tries again.
- The keys in the data folder stay where they are. Stored bank credentials and two-factor entries keep working.
- The first start takes longer than usual because of the copy. Docker may mark the container as "unhealthy" during that time. It does not cancel the start.

You see the result in three places:

- The log has a line such as "Übernahme abgeschlossen und geprüft: 19 Tabellen, 1.234 Zeilen, Dauer … s, Gesamt-Prüfsumme …" (move completed and verified).
- In the app administration the tab **Server** shows on the card **Database**: "Moved from PostgreSQL on …: 19 tables, … rows, verified."
- The activity log has the entry **Database moved**.

### Docker Compose with the PostgreSQL that comes with Klarix

Keep this order. It makes sure Klarix finds the data.

1. Update Klarix **as usual, still with your current Compose file**. That works by one click (section 14.5) or with `docker compose pull` and then `docker compose up -d`.
2. Wait until Klarix is reachable again. On the first start it copies the data. Check with `docker compose logs klarix` that the line "Übernahme abgeschlossen und geprüft" appears.
3. Open Klarix and check your data. The tab **Server** of the app administration shows "Moved from PostgreSQL on …".
4. From the release page download the new file `klarix-compose.yaml` and save it as `compose.yaml`. It replaces the old file. Your `.env` stays. `POSTGRES_PASSWORD` may stay in it, Klarix does not need it any more.
5. Run `docker compose up -d --remove-orphans`. This removes the containers `postgres` and `postgres-backup`. The volume with the old PostgreSQL data (`klarix_postgres_data`) and the folder `backups` stay.
6. If Klarix later reports that the updater is outdated, run `docker compose pull updater` and `docker compose up -d updater`. After a successful update the updater otherwise replaces itself (section 16.8). The new updater also tidies up old backup files of its naming form `klarix-….dump`.
7. You may keep the volume `klarix_postgres_data`. If you do not want it any more, delete it only when everything is right: `docker volume rm klarix_postgres_data`.

> [!WARNING] Do **not** swap the Compose file (step 4) **before** the update (step 1). The new file does not know PostgreSQL. Klarix would then not find its data and would not start with an empty database, but stop with the message "In … liegt eine bestehende Klarix-Installation" (see below). Then use the old Compose file again. Also never run `docker compose down -v`: it deletes the volume `klarix_data` as well.

### Unraid and Docker with a PostgreSQL server of your own

Klarix can also fetch the data from a PostgreSQL server that is not part of Klarix. For that it needs the previous settings: `DB_HOST`, `DB_PORT`, `DB_NAME`, `DB_USER` and `DB_PASSWORD`. On Unraid the fields are called **Old PostgreSQL: …** (advanced settings). Instead of `DB_PASSWORD`, `DB_PASSWORD_FILE` also works, the path to a file with the password.

1. In the existing container **leave all previous database settings in place**. Do not change the path at **App Data**.
2. Update the container as usual (on Unraid: Docker tab, **Check for Updates**, **Update**).
3. Check in the log (on Unraid: Docker tab, Klarix icon, **Logs**) that "Übernahme abgeschlossen und geprüft" appears. Check your data in Klarix.
4. At every further start, as long as `DB_HOST` is set, Klarix compares the PostgreSQL database with the state of the move. If it is unchanged it reports: "PostgreSQL … ist seit der Übernahme am … unverändert. Die DB_*-Angaben werden nicht mehr gebraucht." (unchanged since the move, the DB_* settings are no longer needed).
5. When you are satisfied, **remove** the database settings from the container. On Unraid: **Edit**, remove the variables, **Apply**. Your PostgreSQL server and its data stay untouched. Klarix never changes them. What happens to them is up to you.
6. Do **not** remove the settings **before** the move. Without them and without `klarix.db` Klarix does not start.

The path at **App Data** stays as it is. `klarix.db` is created in that folder.

### Trying it first (dry run)

You can run the move through beforehand. The **dry run** copies and checks everything like the real move, but writes only a probe file `klarix-probe-<date>-<time>.db` into the data folder. It changes neither PostgreSQL nor `klarix.db`. The result is a line in the terminal: "Probelauf abgeschlossen und geprüft: … Tabellen, … Zeilen, … Probedatei …" (dry run completed and verified).

With **Docker Compose** you proceed like this, in the folder with your current Compose file. The dry run needs the new version, but the current one may still run:

1. Download the new version without starting it: `docker compose pull klarix`.
2. Start the dry run: `docker compose run --rm klarix import --probe`.
3. Show the exit code: `echo $?`.

On **Unraid** you do not normally need the dry run: Klarix checks the copy before it publishes it anyway, and leaves PostgreSQL unchanged.

This is what the **exit codes** (numbers that a program returns at the end) mean:

| Code | Meaning |
|---|---|
| 0 | The dry run is done and verified. Or: the PostgreSQL database holds no Klarix data, so there is nothing to check. |
| 1 | The dry run failed. The cause is in the line before. Often `DB_HOST` is missing, or PostgreSQL is not reachable (table below). |
| 2 | Not an error: the PostgreSQL database is still at an older state. The dry run never changes PostgreSQL and therefore stops. The real move first brings it up to date. |

The probe file holds a copy of your data. Protect it like the database. It is not used. You can delete it, with Docker Compose for example with `docker run --rm -v klarix_data:/data alpine sh -c "rm /data/klarix-probe-*.db"`.

### Starting the move by hand

Normally Klarix copies the data by itself at start. You can also trigger the move without starting the app, with the command `import`. With Docker Compose that is `docker compose run --rm klarix import`, after Klarix has been stopped (`docker compose stop klarix`). The command has these exit codes:

| Code | Meaning |
|---|---|
| 0 | The data is moved and verified. Or: there was nothing to move because there is no Klarix data in PostgreSQL. |
| 1 | The move failed or was refused, for example because `DB_HOST` is missing or Klarix is still running. The cause is in the line before; it starts with "Abgebrochen:" (aborted). No `klarix.db` is created. |
| 3 | There is already a `klarix.db` in this data folder. The command did nothing. |

### When something does not work

Klarix stops the start with **one** line that begins with "Start abgebrochen:" (start aborted). You find it in the log. With Docker the container then restarts with a growing pause. The same line is in the log every time. During a move the PostgreSQL database stays unchanged.

| The line begins with | What it means | What you do |
|---|---|---|
| "Die Übernahme aus PostgreSQL (…) ist fehlgeschlagen: …" (the move from PostgreSQL failed) | The move failed. No `klarix.db` was created. After the colon is the cause (see the next table). At the end is an error ID. | Fix the cause and restart. Klarix tries the move again at every start. |
| "In … liegt eine bestehende Klarix-Installation …, aber noch keine klarix.db, und DB_HOST ist nicht gesetzt" (an existing installation, but no klarix.db and DB_HOST is not set) | Klarix protects you from an empty restart. The data folder holds keys of an earlier installation but no database file. Usually the database settings were removed too early or the new Compose file was put in place too early. | Enter the previous settings (`DB_HOST`, `DB_PORT`, `DB_NAME`, `DB_USER`, `DB_PASSWORD`) again, or use the old Compose file again. Restart. If you **deliberately** want to start over with an empty database, set `KLARIX_NEW_DATABASE=1` once and remove it again after the start. |
| "Die PostgreSQL-Datenbank … wurde nach der Übernahme am … noch geändert" (the PostgreSQL database was changed after the move) | After the move an older Klarix version, for example after a rolled-back update, kept working in PostgreSQL. Klarix does not decide on its own which data is valid. | See "Repeating the move" below. To keep the data from the file: remove `DB_*`. To take the data from PostgreSQL again: set `KLARIX_POSTGRES_REIMPORT`. |
| "Die Datenbankdatei … fehlt, obwohl in diesem Datenordner schon eine Klarix-Datenbank war" (the database file is missing although there was already a Klarix database) | The file `klarix.db` has disappeared, but the marker `klarix-database.json` in the data folder knows it. Klarix does not silently start over. | Restore a backup (section 17.2). To deliberately start over, delete the file `klarix-database.json` in the data folder. |
| "Die Datenbank … stammt von einer neueren Klarix-Version (Migration … ist hier unbekannt)" (the database is from a newer Klarix version) | You started an older version on a database of the newer one. Klarix never switches to an older version. | Start the newer version again. Or restore a backup that this version made (section 17.2). |
| "Die Datenbank … enthält Datenbank-Objekte, die Klarix nie anlegt (Trigger …, Sicht …)" (the database contains database objects that Klarix never creates: triggers, views) | The file `klarix.db` contains a trigger or a view. Klarix never creates any. They could run commands inside the app. This happens when a file that does not come from Klarix was copied by hand as `klarix.db`. The database was not changed. | Quit Klarix and restore a clean backup with the command `restore` (section 17.2). Do not copy backups by hand. |
| "Ein anderer Klarix-Prozess nutzt den Datenordner … bereits (Sperrdatei klarix.lock)" (another Klarix process already uses the data folder) | A second Klarix instance or a command such as `restore` or `import` uses the same data folder. Only one is allowed per data folder. | Stop the other instance or wait until the command is finished. |
| "Die Sicherung vor der Datenbank-Aktualisierung (… Migrationen) ist fehlgeschlagen: …" (the backup before the database update failed) | Klarix never updates the database without a verified backup. The database was not changed. Usually space is missing. | Make room in the data folder (or in the backup folder) and restart. |
| "Die Datenbank … konnte nicht geöffnet oder eingerichtet werden: … Fehler-ID …" (the database could not be opened or set up) | The file cannot be opened or set up. | Check that the data folder is writable for `PUID` and `PGID` and that the drive is not full or damaged. The details are in the log with the error ID. |
| "SQL Server wird nicht mehr unterstützt" or "DB_PROVIDER=… ist kein gültiger Wert" (SQL Server is no longer supported / not a valid value) | The setting `DB_PROVIDER` has a value that no longer exists. | Remove `DB_PROVIDER`. |

This is what can follow the colon when the move fails:

| Cause | What you do |
|---|---|
| PostgreSQL ist nicht erreichbar (…) (not reachable) | Does the PostgreSQL server run? Are `DB_HOST` and `DB_PORT` right, and can the Klarix container reach the server? With Docker Compose the host of the database that comes with Klarix is called `postgres`. |
| Anmeldung als … abgelehnt; DB_USER und DB_PASSWORD prüfen (sign-in refused) | User or password is wrong. |
| die Datenbank … gibt es auf diesem Server nicht; DB_NAME prüfen (the database does not exist on this server) | The name is wrong. Klarix never creates a PostgreSQL database itself. If `DB_NAME` is empty, Klarix uses the name `fluxo`, the name of the older versions. |
| die PostgreSQL-Datenbank stammt von einer neueren Klarix-Version (the PostgreSQL database is from a newer version) | The database was last used by a newer version. Use that one or a newer one. |
| die Tabelle … fehlt in PostgreSQL / die Spalte … gibt es nur in … / die Spalte … hat in PostgreSQL den Typ … (a table is missing / a column exists only in … / a column has another type) | The database does not look like a Klarix database, for example because `DB_NAME` points to a wrong database or tables were changed by hand. Check `DB_NAME`. If it is right, report the error with the error ID in the project on GitHub. |
| Tabelle …: n Zeilen in PostgreSQL, m in der neuen Datei / Tabelle …: der Inhalt weicht ab (row count or content differs) | The check of the copy found a difference. This should never happen. Nothing was moved. Restart. If it happens again, report the error with the error ID in the project on GitHub. |
| die neue Datei hat die Prüfung nicht bestanden / Fremdschlüssel verletzt in … (the new file failed the check / foreign key violated) | The copy was not consistent in itself. Check that the drive of the data folder is fine. If it happens again, report the error with the error ID. |
| zu wenig Platz im Datenordner: … MB nötig, … MB frei (not enough space in the data folder) | Make room in the data folder. Klarix reckons with one and a half times the size of the PostgreSQL database plus 50 MB. |
| PostgreSQL meldet: … (PostgreSQL reports) | PostgreSQL reported an error that Klarix passes on here. Check the user's rights on the database. |

If after the colon it says "…, bis auf n ausgeführte Migration(en)" (except for n migrations that were run), Klarix has brought PostgreSQL's table structure up to date. Your data is unchanged.

These are **warnings** where Klarix starts anyway:

- "DB_HOST ist gesetzt, wird aber ignoriert: die Daten liegen bereits in …": the data is already in `klarix.db`. Remove the database settings.
- "PostgreSQL … ist nicht erreichbar; der Vergleich mit dem Stand der Übernahme entfällt bei diesem Start": Klarix keeps running with `klarix.db`. If the PostgreSQL server no longer exists, remove the database settings.
- "Der Datenordner … liegt auf einem Netz- oder FUSE-Dateisystem": see section 19.5.

### Tidying up after the move

- Remove the database settings (`DB_*`) as soon as everything is right. With Docker Compose they are no longer in the new Compose file. As long as they are set, Klarix compares the PostgreSQL database with the state of the move at every start. The card **Database** reminds you as soon as PostgreSQL is unchanged: "The PostgreSQL settings (DB_HOST and the other DB_* values) are no longer needed. Remove them once everything is right; the PostgreSQL database itself stays unchanged."
- What happens to the PostgreSQL database is up to you. Klarix never deletes it. My advice, not a must: keep it for a few weeks as an additional backup.
- Delete a probe file `klarix-probe-….db` if you created one.

### Repeating the move

You can take the data from PostgreSQL once more after the move, for example if you kept working in PostgreSQL after a rolled-back update. The existing file is not lost in the process.

1. Leave `DB_HOST` and the other database settings set.
2. Set the setting `KLARIX_POSTGRES_REIMPORT` to a new value, best today's date, for example `2026-12-05`.
3. Restart Klarix. It takes the data over once more. The existing `klarix.db` stays in the data folder as `klarix.db.replaced-<time>`.
4. The move runs only if the value differs from the one used last. If the setting stays unchanged, nothing happens at the next start. If the repeat fails, the existing `klarix.db` stays in use.

If the new version never finished starting after the move, Klarix takes the data over again by itself when PostgreSQL has changed. The existing file is kept in that case as well.

By hand it works too: stop Klarix, **move** `klarix.db`, `klarix.db-wal`, `klarix.db-shm` and `klarix-database.json` out of the data folder to another place (do not delete them) and start Klarix with the database settings set.

# 17 Backup and restore {#backup}

Klarix stores everything in the **data folder**. In it are:

| What | What for |
|---|---|
| The database `klarix.db` (while Klarix runs, with the helper files `klarix.db-wal` and `klarix.db-shm`) | Accounts, transactions, budgets, users, settings |
| The keys: the file `klarix_secrets.env` (with installations from the Fluxo era `fluxo_secrets.env`) and the folder `keys` | Signature of the sign-in and encryption of the bank credentials |
| The folder `backups` | the automatic backups of the database |

Where the data folder is: with Docker Compose in the volume `klarix_data` (inside the container `/data`), on Unraid in the field **App Data** (default `/mnt/cache/appdata/klarix`, with older installations often `/mnt/user/appdata/klarix` or `…/fluxo`), in the Windows program in `%LOCALAPPDATA%\SushiFlux\Klarix` (section 16.4).

> [!WARNING] Without the encryption key in the data folder Klarix can no longer read the stored bank credentials. You would have to create the bank connections again. A backup of the database alone is therefore not enough. Back up the keys too.

> [!NOTE] Never simply copy `klarix.db` while Klarix is running. Part of the newest changes is then still in the helper file `klarix.db-wal`, and the copy would be incomplete. Take the finished backups from the folder `backups`, or stop Klarix first.

## 17.1 Backing up

### Automatically: Klarix backs up by itself

Klarix backs up its database by itself. You do not need to set anything up or add a service:

- **When:** two minutes after every start, then every 6 hours (`KLARIX_BACKUP_INTERVAL_HOURS` with Docker Compose, otherwise `BACKUP_INTERVAL_HOURS`). Also **before every update of the database**, when a new version needs changes to the database. Without this backup Klarix does not update the database.
- **How:** Klarix uses SQLite's backup function. It delivers a consistent state even if someone is writing at that moment. Klarix never copies the running file.
- **Verified:** Every copy is then checked (integrity, links between the tables, readable migration history) and gets a checksum file `.sha256` next to it. Klarix throws away a copy that does not pass the check.
- **Only on changes:** An automatic backup is kept only if the data has changed since the last kept one. So an empty database after a data loss never pushes out the last good backups.

The files are called `klarix-<year><month><day>-<time>.db`, for example `klarix-20261205-100512.db`. The time is UTC. They are in these folders:

| Folder in `backups` | When | How long |
|---|---|---|
| `auto/recent` | the regular backups | the newest 20 (`BACKUP_KEEP_RECENT`) |
| `auto/daily` | the first kept backup of each day | 60 days (`BACKUP_KEEP_DAILY_DAYS`) |
| `before-migration` | before an update of the database | the newest 10 |
| `manual` | created by you with **Back up now** | never deleted automatically |
| `before-restore` | the state that a restore replaced (section 17.2) | never deleted automatically |

Where the folder `backups` is, you set with `BACKUP_PATH` (section 16.6). The default is `backups` in the data folder. On Unraid the field **Backups** of the template sets another place, for example a folder on the array. The files are readable only for the user Klarix runs as (`PUID`). They contain the whole database, so also the encrypted bank credentials, but not the keys. Protect the folder like the database itself.

If an automatic backup fails, Klarix writes a warning to the log and shows it on the card **Database** (section 14.7). Klarix keeps running.

### By hand: Back up now

You create a backup right away like this:

1. Open the **App administration** and the tab **Server** (section 14.7).
2. On the card **Database** click **Back up now**.
3. Klarix writes "Backup created: …" with the file name and size. The file is in the folder `manual`. The entry **Backup created** in the activity log belongs to it.

If the backup fails, Klarix shows a message with the button **Copy**:

| Message | What it means | What you do |
|---|---|---|
| A backup is already running. Try again in a minute. (`backup.busy`) | Another backup is in progress. | Wait a minute. |
| Not enough space for the backup in …: … MB needed, … MB free. (`backup.disk_space`) | There is not enough room in the backup folder. Klarix needs room for the database with its write-ahead log plus 10 MB. | Make room or choose another folder (`BACKUP_PATH`). |
| The backup failed (error ID …). The details are in the server log. (`backup.failed`) | The copy could not be created or did not pass the check. The database is unchanged. | Read the log (with Docker Compose `docker compose logs klarix`) and look for the error ID. Report the error in the project on GitHub if the cause stays unclear. |

### What you should do in addition

The backups are on the same computer as Klarix, with Docker Compose even in the same volume. If the computer or the volume is lost, they are gone too. So copy them regularly to a **different** drive or computer, together with the keys.

**Docker Compose.** This command packs the keys and all backups into an archive in the current folder. It only reads and never copies the running database file. If you have an installation from the Fluxo era, replace `klarix_secrets.env` with `fluxo_secrets.env`:

```bash
docker run --rm -v klarix_data:/data:ro -v "$PWD":/out alpine tar czf /out/klarix-backup.tar.gz -C /data keys klarix_secrets.env backups
```

**Unraid.** With your usual tool copy the folder `backups` (or the folder you entered at **Backups**), the folder `keys` and the file `klarix_secrets.env` (with older installations `fluxo_secrets.env`) from the App Data folder to another drive. If you copy the **whole** App Data folder including `klarix.db`, stop Klarix first.

### The updater's backups (Docker Compose)

With an update by one click the updater also backs up the database itself (section 14.5). It puts the copy in the folder `KLARIX_BACKUP_DIR`, by default `backups` next to the Compose file. The folder is deliberately on the computer and not in a Docker volume. If you remove the volumes, these backups stay. The files are called `klarix-<old version>-to-<new version>-<date>-<time>.db`, with a checksum file `.sha256` next to them. The updater keeps the backups of the last three successful updates.

If the updater is stopped in the middle of the backup, for example because the computer restarts, it starts the old version again at its next start (section 14.5). It also tidies up the files of that one update in the folder `backups`:

- A file ending in `.tmp` is incomplete. The updater deletes it, and also a hidden `.tmp` file whose name starts with a dot.
- If only the `.sha256` file is missing and the backup can be verified, the updater adds the checksum. The backup is then as after a normal update.
- If the `.sha256` file is missing and the backup cannot be verified, the updater renames it to `klarix-….db.unverified`. The log (`docker compose logs updater`) then says "… ist nicht vollständig lesbar und hat keine Prüfsumme" (is not completely readable and has no checksum).

A file ending in `.unverified` does **not count as a verified backup**. Do not rely on it. The database has been put back to the state before the update anyway, so you do not need the file. The updater deletes it itself when it tidies up after the next successful update.

### Windows program

In the program Klarix backs up the database by itself (section 16.4). You create a backup by hand with **Back up now** on the **Program** tab (section 14.7). Copy the folder `backups` and the folder `keys` from `%LOCALAPPDATA%\SushiFlux\Klarix` to a **different** drive regularly. In Klarix you open the folder with **Open data folder**.

The keys in `keys` are tied to your Windows account. You cannot use them on another PC or in another Windows account. You have to enter the bank PINs there again.

## 17.2 Restoring

When you restore, a backup replaces the **whole** database. Klarix puts the current state into the folder `before-restore` first, so that you have a way back. Klarix itself must be **stopped** for this, otherwise the command refuses.

You can restore a backup of an **older** Klarix version into a newer app. At the next start Klarix updates the database, with a backup before. Not the other way round: you restore a backup of a newer version only into the version that made it. Otherwise Klarix refuses it and changes nothing.

### Docker Compose

Run the commands in the folder with the Compose file.

1. Show the available backups: `docker compose run --rm klarix restore`. Without a name the command lists the newest 20. It ends with the code 1 in that case, which is correct. Choose a file, for example `klarix-20261205-100512.db`.
2. Stop the app and the updater so that nobody writes: `docker compose stop klarix updater`.
3. Restore the backup. Replace the name with yours: `docker compose run --rm klarix restore klarix-20261205-100512.db`. Klarix searches the name in all folders under `backups`.
4. The output shows what happens: the backup is checked, the previous state is saved, the backup is put in place. At the end every table is listed with its number of rows, followed by "Klarix kann jetzt wieder gestartet werden." (Klarix can be started again now).
5. Start the app again: `docker compose start klarix`.
6. Open Klarix and check your data.

The command checks the backup **before** it changes anything: the checksum from the `.sha256` file, the integrity and the version. If it does not pass, the database stays unchanged. The command refuses a file with a helper file `-wal` next to it, because that is the copy of a running database. Take a backup from the folder `backups`. It also refuses a backup that contains triggers or views. These are database objects that Klarix never creates and that could run commands inside the app.

The `.sha256` file only detects a **damaged** backup, not a **swapped** one: whoever can replace the backup can replace the checksum file next to it as well. Keep your backups in a place where only you can write.

A backup of the updater (folder `backups` next to the Compose file) is not in Klarix's own folder `backups`. Mount the folder for that and give the path:

```bash
docker compose run --rm -v "$PWD/backups":/restore-src:ro klarix restore /restore-src/FILE
```

You restore the **data folder** (keys and backups) from the archive `klarix-backup.tar.gz` that you made in section 17.1. Run the commands in the folder where the archive is:

1. Stop the app: `docker compose stop klarix`.
2. Unpack the archive into the volume:

    ```bash
    docker run --rm -v klarix_data:/data -v "$PWD":/in:ro alpine tar xzf /in/klarix-backup.tar.gz -C /data
    ```

3. Start the app again: `docker compose start klarix`.

The command replaces files of the same name in the volume `klarix_data`. Owner and permissions of the files come from the archive. If you also need the database from a backup, do that afterwards with the command `restore`, before you start the app.

### Unraid

On Unraid you use the `restore` command in a one-off container. The data folder is the App Data folder, here `/mnt/cache/appdata/klarix`. Use your own path. The container with the app stays **stopped** meanwhile.

1. Stop the container: tab **Docker**, Klarix icon, **Stop**.
2. Open the shell of the Unraid server.
3. Show the available backups: `docker run --rm -v /mnt/cache/appdata/klarix:/data ghcr.io/sushiflux/klarix:latest restore`. Without a name the command lists the newest 20. It ends with the code 1 in that case, which is correct. Choose a file, for example `klarix-20261205-100512.db`.
4. Restore the backup. Replace the name with yours: `docker run --rm -v /mnt/cache/appdata/klarix:/data ghcr.io/sushiflux/klarix:latest restore klarix-20261205-100512.db`. Klarix searches the name in all backup folders.
5. The output shows what happens: the backup is checked, the previous state is saved, the backup is put in place. At the end it says "Klarix kann jetzt wieder gestartet werden." (Klarix can be started again now).
6. Start the container again: tab **Docker**, Klarix icon, **Start**.
7. Open Klarix and check your data.

Adjust three details if needed:

- If you entered your own folder in the field **Backups**, mount it too: `-v <your backup folder>:/backups`. Otherwise the backups are in the folder `backups` of the data folder.
- Instead of `latest`, use the tag your container uses (`beta` or `nightly`). It must be the same version as the backup or a newer one.
- If you changed `PUID` and `PGID`, pass them with `-e PUID=<value> -e PGID=<value>`. The defaults are 99 and 100.

If the backup lies outside these folders, mount its folder read-only and give the path, for example `-v /mnt/user/backups:/restore-src:ro` and `restore /restore-src/FILE`.

> [!WARNING] Do **not** copy a backup into the data folder by hand as `klarix.db`. The `restore` command checks the file before it changes anything and saves the previous state. A file copied by hand is only checked at the start. Klarix does not start if it contains triggers or views that it never creates (section 16.10).

### Windows program

The program has no button for restoring. You exchange the file by hand. The data folder is `%LOCALAPPDATA%\SushiFlux\Klarix`.

1. Quit Klarix.
2. Open the data folder in Windows Explorer and create a folder `backups\before-restore` in it if it does not exist yet.
3. Move `klarix.db` **together with its helper files** `klarix.db-wal` and `klarix.db-shm` into this folder. If one of the helper files does not exist, that is fine. If an old helper file `-wal` stays next to the restored file, it destroys it.
4. Copy the backup you want from the folder `backups` into the data folder and name it `klarix.db`.
5. Start Klarix and check your data.

Check your backup now and then by restoring it on a test computer. Only a backup that can be restored helps in an emergency.

# 18 Privacy: what is stored where {#privacy}

Klarix runs on your own server. You decide who can access it.

**On the server, in the database file `klarix.db`:**

- User accounts with name, display name and (optionally) email address. Klarix never stores passwords in plain text, only as check values that cannot be reversed.
- Your accounts, bookings, categories, budgets, savings goals and loans.
- The **credentials for your bank** (username and PIN). They are encrypted with AES-256-GCM. Klarix keeps the key for this in the data folder, separate from the database.
- The entries of the activity log with time, action and IP address.
- Signed-in sessions, as a check value (hash) of the renewal token.

**In the data folder on the server:** the database file `klarix.db`, Klarix's keys, the automatic backups in the folder `backups` and, until the setup, the setup code.

**In the backup folders on the server:** the automatic backups of the database (folder `backups` in the data folder or your `BACKUP_PATH`) and, with Docker Compose, the updater's backups before an update. They contain the whole database, so also the encrypted bank credentials, but not the keys. Only the user Klarix runs as (`PUID`) can read them.

**In your browser:** the sign-in (a token), your choice of light or dark, language, design and text size, the account you last chose in the account selection, which hints of the live help you have seen, the state of the sidebar and some views such as the account selection of the balance tile. The period and the chart views of the dashboard are stored on the server with your user account. A cookie serves to renew the sign-in. It is invisible to the page's scripts and is sent only to Klarix.

**Who Klarix talks to:**

- **your bank**, when you fetch transactions (directly, via FinTS),
- **api.github.com**, to look for new versions. The request contains no data of your installation. An administrator can set the automatic check to "Manual only".
- **GitHub** and the image registry **ghcr.io**, when the updater installs an update: it loads the list of releases and the new image. No data of your installation goes out then either.

Klarix uses no advertising or analytics services and loads no fonts or scripts from foreign servers. The category suggestions and the anomalies are also calculated on your server.

# 19 Troubleshooting and common questions {#troubleshooting}

Every error message from Klarix is fully readable and has an **error ID**. With **Copy** you take it over. An administrator finds the error ID in the server's log with the addition "Fehler-ID" (German for error ID) and the technical reason.

## 19.1 Sign-in and account

**On the first visit I see no account and do not know the setup code.**
With Docker and Unraid the code is in Klarix's log (line "Ersteinrichtung offen") and in the file `setup-code.txt` in the data folder (section 2.1). If the file is missing, restart Klarix: as long as no account exists, it creates the file again and writes the code to the log again. The log shows the line at every start as long as the setup is open. If you do not find it, for example because the log is cut off, read the file (with Docker Compose: `docker compose exec -u 1000:1000 klarix cat /data/setup-code.txt`). In the Windows program there is no setup code (section 16.4).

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
After 8 minutes without input Klarix warns, after 10 minutes it signs you out (section 2.4). If you are signed out earlier, check the date and time of the computer.

## 19.2 Reachability

**I see "Unbekannter Hostname …" (unknown host name).**
The name under which you open Klarix is not in `ALLOWED_HOSTS`. Enter it (section 16.5) and restart Klarix. Through the IP address it always works.

**Behind the reverse proxy passkeys do not work, or all visitors count as the same person.**
The proxy's address is missing in `TRUSTED_PROXIES` (section 16.5).

**Klarix shows "offline" or "maintenance".**
With "offline" the server does not answer. Check whether the container is running. With "maintenance" the maintenance mode is on (section 14.4). Only an administrator can switch it off.

**Klarix does not start and the container exits.**
Read the container's log. Klarix names the reason: for example a data folder that is not writable, `PUID` or `PGID` with the value 0, a key that is too short or a known placeholder, or a line that begins with "Start abgebrochen:" (start aborted). The messages about the database and what you do in each case are in section 16.10.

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
The project's releases are then not reachable for the search. The message is a notice, not a fault in your installation. Klarix asks again on the next search. In isolated networks you set the automatic check to **Manual only** (section 14.5).

**An update in the Windows program does not work.**
The window shows a message with an error ID. What it means and what you do is in the table in section 16.4. The installed version keeps running unchanged.
**The update window has no button "Update".**
Then Klarix does not install the update itself. In the app administration, tab **System**, card **Updates**, look at **Installation**:

- "By hand, the steps are in the update window": the updater is not switched on or does not run. Switch it on (section 16.8) or install by hand.
- "By hand (the updater is not ready)": the updater runs but reports a problem. Check `docker compose ps` and `docker compose logs updater`. The reason is in the update window.
- "The updater is not responding: no sign of life for more than 90 seconds": the service `updater` does not run. Start it with `docker compose up -d` (this works only if `COMPOSE_PROFILES=updater` is in `.env`, section 16.8). If it restarts again and again, read `docker compose logs updater`. If it says that the folder `/update` belongs to another user, Klarix and the updater have a different `PUID` or `PGID`.
- "By hand: Klarix is not allowed to read the updater's exchange folder (…)": Klarix and the updater have a different `PUID` or `PGID`. Both values come from `.env` and must be the same. Check them there and run `docker compose up -d`. The update window shows the command to copy. More in section 16.8.
- "The updater (…) speaks a different protocol": it is older than Klarix. Update it with `docker compose pull updater && docker compose up -d updater`.

**The update reports "Update not installed".**
Before any change the updater found something unusual and changed nothing. The code in the message shows the reason. Fix it. Then in the window click **Try again**, which looks for updates once more, and after that **Update**:

| Code | What it means and what you do |
|---|---|
| `updater.disk_space` | Not enough space. The message names the place: the backup folder or Klarix's data folder. Make room there or enlarge the volume. |
| `updater.disk_unmeasurable` | The free space could not be measured. To be safe nothing was changed. The cause is in the details. |
| `updater.image_pinned` | The Compose file names a fixed version number for Klarix. Use `latest` or `nightly` (`KLARIX_TAG`). |
| `updater.mounts_differ` | A folder of the app is a relative path and would be resolved differently in the updater. Use named volumes or absolute paths. |
| `updater.reboot_pending` | A restart is pending on the computer. Restart it and try again. |
| `updater.docker_unreachable` | Docker is not reachable for the updater. Check the path of the socket (`DOCKER_SOCKET`). |
| `updater.pull_failed`, `updater.source_failed` | The image or the list of releases could not be loaded. Check the computer's internet connection. If Docker reports a missing permission for `klarix-updater`, the image is not publicly retrievable. |
| `updater.db_unreachable` | The updater cannot reach the database file or the data folder. The reason is in the details. `data_file_missing` means: there is no `klarix.db` in the data folder. Check whether Klarix has been started once, and read `docker compose logs updater`. |
| `updater.request_expired` | The request is too old or the server's clock is wrong. Check the clock. |
| `updater.target_outdated`, `updater.target_not_offered` | There is a newer version meanwhile, or the requested one is not in the list. Check for updates again. |
| `update.updater_not_responding` | The updater did not take over the request for 60 seconds. Check `docker compose logs updater`. |

**The update reports "Update failed", and the old version is running again.**
The new version was not healthy or could not be started. Klarix returned to the old version and its data (section 14.5). With **Copy** you take over the complete message with the updater's log. If the code is `updater.health_timeout`, the new version needed too long to start. With a very large database a higher value for `UPDATER_HEALTH_TIMEOUT` helps (section 16.6). Otherwise wait for the next version or report the error in the project on GitHub, with the **error ID** and the copied log.

**The update reports "Update failed: action needed".**
The return to the old version failed too. Klarix may not be running. The window shows the exact steps with your values, and the updater writes them to its log (`docker compose logs updater`). The steps have this form, in the folder of the Compose file:

1. Stop the app: `docker compose stop klarix`.
2. Get the database back. If the verified copy still exists, you rename it back. The exact commands are in the steps. Otherwise you fetch the verified backup from before the update out of the folder `backups`: the command in the steps puts it back as `klarix.db` and saves the current state in the data folder as `klarix.db.failed-…`. Without the updater container you rename `klarix.db`, `klarix.db-wal` and `klarix.db-shm` yourself and copy the backup in as `klarix.db` (section 17.2).
3. Set the old image as channel tag again: `docker tag <old image> ghcr.io/sushiflux/klarix:<channel>`.
4. Recreate the app: `docker compose up -d --no-deps --force-recreate --pull never klarix`.
5. Check with `docker compose ps klarix` and `docker compose logs klarix`.

Rely on the commands from the window or the log, because they contain the right names.

**The card says "Klarix is not reachable again".**
After an update Klarix was not reachable for 15 minutes. On the server check `docker compose ps`, `docker compose logs updater` and `docker compose logs klarix`. The page keeps trying.

**I started the update, but Klarix says "waiting for the updater".**
The updater has not taken over the request yet. After 60 seconds Klarix stops and reports `update.updater_not_responding`. Check that the service `updater` runs.

**The update reports "Update interrupted · nothing reset" (`updater.recovery_skipped`).**
The updater was stopped in the middle of the update and deliberately reset nothing when it started again. The message reads: "The updater was stopped in the middle of the update and reset nothing when it started again, because Klarix had been changed by hand in the meantime or kept running for too long (installation_changed). Klarix runs as it is set up now. What is left of the update and how to remove it is in the updater's log." The reason is in brackets. `installation_changed` means: you changed Klarix by hand in the meantime. `stale_run` means: the last step of the update is more than one hour old and the new version does not run healthy. The database was then not swapped back, because data may have been added since. This is how you go on:

1. Check that Klarix runs the way you want it: `docker compose ps` and the version under **Settings**, tab **Help and info**.
2. Read `docker compose logs updater`. Under "Reste dieses Laufs" (leftovers of this run, in German) it says what is left of the update, each with the command that removes it. You do not have to remove any of it: the next successful update tidies these leftovers up. If you want to keep the backup from before the update, copy it somewhere else first.
3. After that a new update can run.

**After an update it says "The updater was restarted in the middle of the update", or the folder `backups` holds a file with `.unverified`.**
The updater was stopped or ended during the update, for example by `docker compose stop updater` or a restart of the computer. At its next start it put the run in order. Klarix then shows "Update failed" with the code `updater.interrupted` and the message "The updater was restarted in the middle of the update. It restored the state from before the update." The old version is running. It can also end differently (section 14.5): if the new version had already started and runs healthy, it stays, and the update counts as successful. If the return to the old version fails, Klarix shows "Update failed: action needed" (see above). A file with `.unverified` is a backup of this update that could not be read. What to do with it is in section 17.1. Try the update again afterwards, once the old version is running.

## 19.5 Database and backup

**Klarix warns: "Der Datenordner … liegt auf einem Netz- oder FUSE-Dateisystem" (the data folder is on a network or FUSE file system).**
Klarix stores its data in an SQLite file, and SQLite needs a local drive. The card **Database** on the tab **Server** of the app administration shows the same warning. On network shares and on Unraid's user shares (`/mnt/user`) SQLite does not work reliably. Put the data folder on a local drive:

1. Stop Klarix.
2. On Unraid: if your share `appdata` lives only on the cache or a pool, the folder under `/mnt/cache/appdata/klarix` (or `/mnt/<pool>/appdata/klarix`) is the same folder as under `/mnt/user/appdata/klarix`. Then you do not need to copy anything. Otherwise copy the whole data folder to the new place with `cp -a`.
3. Change the field **App Data** (with Docker Compose the volume) to the new path and start Klarix.

**A backup fails.**
The message names the code (`backup.busy`, `backup.disk_space` or `backup.failed`). What they mean and what you do is in the table in section 17.1.

**Klarix does not start, and the log says "Start abgebrochen: …" (start aborted).**
The line names the reason. The messages about the database and what you do in each case are in section 16.10.

**I restored the wrong backup.**
The state before is in the folder `before-restore` under `backups`. Restore it the same way (section 17.2).

**How much space do the backups need?**
Klarix keeps up to about 90 files the size of your database: 20 regular ones, 60 daily copies and 10 before updates. In addition there are your manual backups (folder `manual`) and those of restoring (folder `before-restore`), which Klarix never deletes. Delete the ones you no longer need.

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
| Data folder | folder in which Klarix keeps everything it stores: the database `klarix.db`, the keys and the backups (chapter 17) |
| Docker | program that runs applications in closed "containers" |
| Docker Compose | tool that starts several containers from one shared file (Klarix and updater) |
| Docker socket | interface through which a program controls Docker. Whoever has it has root rights on the computer. Only the updater gets it |
| FinTS | interface through which German banks allow programs to access accounts (formerly HBCI) |
| FinTS URL | internet address under which a bank offers FinTS |
| HTTPS | encrypted connection between browser and server |
| Channel | kind of release: Release (stable), Beta or Nightly (pre-releases) |
| Image | ready-packed program from which Docker starts a container. The tag after the name (`latest`, `beta`, `nightly`) chooses the channel |
| Passkey | key that your device manages and that replaces password and code |
| PostgreSQL | free database program that older versions of Klarix needed for their data. Today only for the one-time move (section 16.10) |
| Checksum | fingerprint calculated from the content of a file or table. The same content gives the same checksum |
| PUID, PGID | numbers of the user and the group a container runs as. They must be the same for Klarix and the updater (section 16.8) |
| Reverse proxy | program in front of Klarix that accepts connections and passes them on |
| Setup code | one-time code for the first administrator account |
| Backup | verified copy of the database that Klarix creates itself (chapter 17) |
| SQLite | database that is stored as a single file. Klarix stores all data in the file `klarix.db` |
| TAN | one-time number with which you confirm an operation at the bank |
| Updater | optional container that installs an update by one click: backup, new version, check, return to the old version on an error (section 16.8) |
| Volume | storage managed by Docker for data, which survives removing the container |
| WAL (write-ahead log) | helper file `klarix.db-wal` into which SQLite writes changes first. It belongs to the database. Never copy or replace it on its own |
| WebView2 | Windows component with which Klarix shows its window in the Windows program (section 16.4) |
| Windows program | Klarix as a program for Windows 11 with its own window, without a browser and a server (section 16.4) |
| Two-factor authentication (2FA) | sign-in with a password and an additional code |
