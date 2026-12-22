// Static counterpart to Pages/Load.cshtml and the full-cap comparison in Budget.cs.
(() => {
    "use strict";
    const field = name => document.getElementById("load-" + name);
    const count = n => n.toLocaleString("en-US");
    const usd = n => n.toLocaleString("en-US", { style: "currency", currency: "USD" });
    const capacity = 60_000 / (100 + 20);
    const input = 2_000, output = 250;

    function recalculate() {
        const jobs = Number(field("jobs").value);
        const share = Number(field("share").value);
        const tier = field("tier").value;
        const pool = Number(field("pool").value);
        const backlog = jobs - capacity;
        const finished = Math.min(jobs, capacity) * 1_440;
        const requested = tier === "none" ? 0 : Math.floor(finished * share / 100);
        const allowed = Math.min(requested, Math.floor(pool / (input + output)));
        const spent = allowed * (input + output);

        // Integer cents per million tokens. Round only the final monthly amount.
        const [prompt, reply] = tier === "standard" ? [80, 320] : [6, 24];
        function monthly(calls) {
            if (tier === "self") return usd(60);
            if (tier === "none") return usd(0);
            return usd(30 * calls * (input * prompt + output * reply) / 100_000_000);
        }

        field("queue").textContent = count(finished) + " local reports per day. " +
            (backlog > 0
                ? `${count(backlog)} jobs queued after one minute, about ${60 * backlog / capacity} seconds of work. ${count(backlog * 1_440)} still waiting after a day.`
                : backlog === 0 ? "No spare capacity. A burst will create a queue."
                : `Room for ${count(-backlog)} more jobs per minute. Try 600 to see the queue.`);
        field("meter").max = Math.max(1, pool);
        field("meter").value = spent;
        field("daily").textContent = tier === "none" ? "Summaries are off. Every completed case gets a local report."
            : `${count(spent)} of ${count(pool)} tokens used today. ${count(allowed)} summaries delivered. ` +
              `${count(requested - allowed)} requests fell back to the local report.`;
        const fixed = tier === "self" || tier === "none";
        field("six").textContent = fixed ? "N/A" : monthly(6 * finished);
        field("uncapped").textContent = monthly(requested);
        field("cap").textContent = monthly(allowed);
        field("rates").textContent = tier === "self" ? "Assume a fixed $60 monthly hosting bill, even with no summaries. Check capacity separately."
            : tier === "none" ? "No model charges. Your local machine still costs money to run."
            : `${usd(prompt / 100)} input and ${usd(reply / 100)} output per million tokens. ` +
              `${count(6 * finished * 30)} calls for six per case versus ${count(allowed * 30)} capped summaries in 30 days.`;
    }

    document.getElementById("budget").addEventListener("change", recalculate);
    recalculate();
})();
