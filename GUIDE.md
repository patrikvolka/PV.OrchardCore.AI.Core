# AI Core – administrator guide

**English** · [Čeština](NAVOD.md)

**AI Core** is the one place where you connect the website to AI services (OpenAI, Anthropic, Google or your own local server) and choose which models other modules may use. It creates no content itself.

Technical details for developers are in [README.md](README.md).

---

## 1. Before you start

You need:

- the **Administrator** role, or the permission described in chapter 7,
- an API key from the provider, or the address of a local server (Ollama, LM Studio, LiteLLM and similar),
- the **AI Core** feature enabled in **Tools → Features**.

> Providers charge by the amount of processed text. Set a monthly spending limit in your account with them.

## 2. Adding a connection

1. Open **Settings → Artificial Intelligence → Connections**.
2. Click **Add connection** and fill in the form.
3. Click **Save**. The page with models opens (chapter 3).

| Field | What to enter |
|---|---|
| **Technical name** | A short name made of lowercase letters, digits, "-" and "_", for example `openai`. It cannot be changed later. |
| **Display name** | The name shown in the admin. Required. |
| **Provider** | **Anthropic (Claude)**, **Google (Gemini)**, or **OpenAI-compatible API** for OpenAI and most local servers. |
| **Endpoint URL** | Leave empty for Anthropic and Google. Otherwise enter the address, for example `https://api.openai.com/v1`, or `http://localhost:11434/v1` for Ollama. |
| **Authentication** | **API key / token** for most services, **None** for a local server without a password, **Value in a custom header** if the service requires it. |
| **Header name** | Only for a custom header, for example `api-key`. |
| **Key / token** | The key from the provider. It is stored encrypted and never shown again. |
| **Timeout (seconds)** | How long to wait for an answer, 5 to 600 seconds, 120 by default. Allow more for a slow local model. |
| **Connection enabled** | Models of a disabled connection are not offered anywhere. |

> The website sends the data that modules work with, such as chat messages or log entries, to this address. Use only services you trust.

## 3. Enabling models

A new connection has no models enabled. Open the list with the **Models** button.

1. The green message **Connection works** confirms that the address and key are correct.
2. Tick **Enabled** for the models you want to use.
3. Check the **Type** and tick the **Capabilities** the model really has. The provider's documentation lists them.
4. Click **Save**.

| Type | Purpose |
|---|---|
| **Chat** | Answering and writing text |
| **Embeddings** | Search by meaning. Not offered by Anthropic. |
| **Image generation** | Creating images. Not offered by Anthropic. |

| Capability | Meaning |
|---|---|
| **Tools** | The model can call functions of the website |
| **Images** | The model understands images on input |
| **JSON** | The model can return structured data |
| **Batches** | Bulk processing, usually at half the price and with results within 24 hours |

If a model is missing from the list, enter its exact ID under **Add a model manually** and save. Then tick its capabilities in the table and save again.

## 4. Choosing a model in other modules

Each module has its own model setting. It offers only enabled models of the right type with the capabilities the module needs.

## 5. Testing and batches

**Settings → Artificial Intelligence → Test** is for a quick check:

- **Chat:** choose a model, write a prompt and click **Send**.
- **Embedding:** choose a model, enter a text and click **Generate**.
- **Chat batch** and **Embedding batch:** submit a small test batch.

The tests call the real service, so they are charged as normal use.

**Settings → Artificial Intelligence → Batches** shows the bulk jobs submitted by modules. Their status is checked every 5 minutes and finished batches stay listed for 30 days. To stop a running batch, click **Cancel**. Results of requests that are already finished will still be delivered.

### Usage

**Settings → Artificial Intelligence → Usage** shows how many tokens the modules used in the last 7, 30, 90 or 365 days, or in a **Custom period**. Tokens are the units providers charge by; one is roughly a part of a word.

To narrow the overview down, choose a module, model, connection, type or processing and click **Show**. The filter applies to the numbers, charts, tables and export. **Reset** shows everything again.

- **Tokens by day** is a chart of use over time. **Split chart by** colors it by module, model, or input and output. Point at a column to see exact numbers.
- **Modules compared** and **Models compared** rank the biggest consumers.
- **Export CSV** downloads daily totals for the filter you have selected. The file opens in Excel.
- **By module** lists each module and the models it used. Tests from the **Test** page are listed under **AI Core**.
- **By day** shows the course over time. Periods longer than 92 days are shown by month.
- The **Batch** label marks bulk processing, which is usually cheaper.
- **Without data** is the number of requests for which the provider did not report tokens, so the real usage is higher.

Counting starts when this version is installed. Earlier use is not included. The page shows no prices; for payments, the provider's invoice is decisive.

## 6. Common tasks

- **Replacing a key:** click **Edit** at the connection, enter the new key and save. An empty field keeps the current key.
- **Turning a model off temporarily:** untick **Enabled**. Modules get it back when you enable it again.
- **Removing a model for good:** tick **Remove**. Modules that used it lose access and need another model.
- **Turning a whole service off:** edit the connection and untick **Connection enabled**.
- **Deleting a connection:** **Delete** also removes all its models.

## 7. Permissions

The **Administrator** role has access automatically. Give access to another role in **Access Control → Roles** with the permission **Manage AI connections and models**. Grant it only to trusted administrators, because it decides where the website sends data.

## 8. Troubleshooting

| Problem | Solution |
|---|---|
| **Connection test failed** | Check the address and key. For a local server, check that it is running and that the web server can reach it, not just your computer. |
| **Missing key** label | The key cannot be read, typically after moving the website to another server. Enter it again in the connection. |
| **This provider requires an API key** | Anthropic and Google cannot be used with the authentication **None**. Choose **API key / token**. |
| A module says **No suitable AI model is enabled** | Enable a model of the right type and tick the capabilities the module needs. |
| A module says **The selected AI model is no longer enabled** | Enable the model again, or choose another one in the module. |
| **Not offered** label at a model | The provider no longer offers the model. Choose a replacement in the modules. |
| A module is missing in **Usage** | It has not used AI in the chosen period, or it does not call AI through AI Core. |
| The answer times out | Increase **Timeout (seconds)** or use a faster model. |
| **Batches** is ticked but submitting a batch fails | The service does not support bulk processing, which is common for local servers. Untick the capability. |
| A batch is **Waiting for the module** | The module that submitted it is disabled. The results are processed after you enable it. |
