// Page widgets for the dashboard study pages: filters, paper and audio buttons, mock test buttons, and the MCQ quiz.
// Taken from js/main.js. The theme toggle and search are handled in the dashboard layout, so they are not repeated here.
$(function () {
 function toast(s){$(".toast").text(s).addClass("show");clearTimeout(window.tt);window.tt=setTimeout(()=>$(".toast").removeClass("show"),2500);}
 $(".filter").on("click",function(){let f=$(this).data("filter");$(this).addClass("active").siblings(".filter").removeClass("active");$(".course-card").each(function(){$(this).toggle(f==="all"||$(this).data("subject")===f);});$(".paper-subject").each(function(){$(this).toggle(f==="all"||$(this).data("subject")===f);});});
 $(".paper-start").on("click",function(){toast("NEET "+$(this).data("year")+" sample practice selected.");});
 $(".paper-subject").on("click",function(){toast($(this).data("subject")+" questions selected.");});
 $(".play-audio").on("click",function(){let p=$(this).text().includes("Pause");$(".play-audio").text("▶ Play preview");$(this).text(p?"▶ Play preview":"Ⅱ Pause preview");toast("Demo audio control — connect lesson audio for playback.");});
 $(".start-test").on("click",()=>toast("Demo test selected. Connect your question bank and timer to begin."));
 const bank={Biology:[["Which cell organelle is primarily responsible for photosynthesis?",["Mitochondria","Chloroplast","Ribosome","Nucleus"],1,"Chloroplasts contain chlorophyll and are the main site of photosynthesis."],["Which molecule carries genetic information in most living organisms?",["DNA","Glucose","Lipids","Starch"],0,"DNA stores hereditary information."],["Which part of a plant absorbs most water from soil?",["Flower","Root hairs","Stem","Fruit"],1,"Root hairs provide a large surface area for water absorption."],["What is the basic structural unit of life?",["Tissue","Organ","Cell","Organ system"],2,"The cell is the basic structural and functional unit of life."],["Which blood cells help defend the body against infection?",["Red blood cells","Platelets","White blood cells","Plasma"],2,"White blood cells are important components of the immune system."]],Chemistry:[["What is the chemical symbol for sodium?",["So","S","Na","N"],2,"Na comes from the Latin name natrium."],["A solution with pH 3 is best described as:",["Acidic","Neutral","Basic","A metal"],0,"Values below pH 7 are acidic."],["Which particle has a negative charge?",["Proton","Neutron","Electron","Nucleus"],2,"Electrons carry a negative electric charge."],["Which bond involves sharing electron pairs?",["Ionic","Covalent","Metallic only","Hydrogen only"],1,"Covalent bonds form when atoms share electron pairs."],["The smallest unit of an element retaining its identity is:",["Cell","Atom","Compound","Mixture"],1,"An atom is the smallest unit of an element retaining its chemical identity."]],Physics:[["What is the SI unit of force?",["Joule","Watt","Newton","Pascal"],2,"Force is measured in newtons (N)."],["Which quantity is measured in watts?",["Energy","Power","Force","Momentum"],1,"The watt is the SI unit of power."],["Speed is calculated as:",["Distance ÷ time","Time ÷ distance","Mass × volume","Force ÷ area"],0,"Average speed equals distance divided by elapsed time."],["Which lens is commonly used to correct myopia?",["Convex","Concave","Cylindrical only","Plane glass"],1,"A concave lens helps correct myopia."],["Approximate acceleration due to gravity near Earth's surface?",["1.8 m/s²","4.9 m/s²","9.8 m/s²","18 m/s²"],2,"The standard approximate value is 9.8 m/s²."]]};

 // Topic and year for each sample question, by position in the subject's list above.
 const meta={Biology:[["Plant Physiology","1st Year"],["Molecular Biology","1st Year"],["Plant Physiology","1st Year"],["Cell Biology","2nd Year"],["Human Physiology","2nd Year"]],Chemistry:[["Atomic Structure","1st Year"],["Ionic Equilibrium","1st Year"],["Atomic Structure","1st Year"],["Chemical Bonding","2nd Year"],["Basic Concepts","2nd Year"]],Physics:[["Units and Measurement","1st Year"],["Work, Energy and Power","1st Year"],["Motion in a Straight Line","1st Year"],["Ray Optics","2nd Year"],["Gravitation","2nd Year"]]};
 let subject="Biology",topic="",year="1st Year",idx=0,answered=false;
 // Questions for the chosen subject, year and topic.
 function entries(){if(!topic)return [];return bank[subject].map((q,i)=>({q:q,topic:meta[subject][i][0],year:meta[subject][i][1]})).filter(e=>e.topic===topic&&e.year===year);}
 // Topics that have questions for the chosen subject and year. Keeps the current topic when it still exists.
 function fillTopics(){let t=[...new Set(bank[subject].map((q,i)=>meta[subject][i]).filter(m=>m[1]===year).map(m=>m[0]))];if(!t.includes(topic))topic="";$("#topic-select").html(`<option value="">Selected Topic</option>`+t.map(x=>`<option value="${x}">${x}</option>`).join("")).val(topic);}
 function render(){
  let list=entries(),total=list.length;answered=false;
  $("#quiz-subject").text(subject.toUpperCase()+" • SAMPLE MCQ");
  $("#quiz-topic").text(topic?topic.toUpperCase():"SELECT A TOPIC");
  $("#answer-feedback").text("");
  if(total===0){if(idx!==0)idx=0;$("#question-text").text(topic?"No sample questions for this topic and year yet.":"Select a topic to start practice.");$("#answer-options").html("");$("#question-count").text("QUESTION 0 / 0");$("#progress-label").text("No questions");$("#progress-fill").css("width","0%");$("#next-question").prop("disabled",true).text("Next Question →");return;}
  if(idx>=total)idx=0;
  let q=list[idx].q;
  $("#question-text").text(q[0]);$("#question-count").text("QUESTION "+(idx+1)+" / "+total);$("#progress-label").text("Question "+(idx+1)+" of "+total);$("#progress-fill").css("width",((idx+1)/total*100)+"%");
  $("#next-question").prop("disabled",true).text(idx===total-1?"Finish Practice ✓":"Next Question →");
  $("#answer-options").html(q[1].map((a,i)=>`<button data-answer="${i}">${String.fromCharCode(65+i)}. ${a}</button>`).join(""));
 }
 $(".subject-select").on("click",function(){subject=$(this).data("topic");idx=0;$(".subject-select").removeClass("active");$(this).addClass("active");fillTopics();render();});
 $("#year-select").on("change",function(){year=$(this).val();idx=0;fillTopics();render();});
 $("#topic-select").on("change",function(){topic=$(this).val();idx=0;render();});
 $("#answer-options").on("click","button",function(){if(answered)return;let list=entries();if(!list.length)return;answered=true;let a=+$(this).data("answer"),q=list[idx].q;$("#answer-options button").each(function(i){if(i===q[2])$(this).addClass("correct");else if(i===a)$(this).addClass("incorrect");});$("#answer-feedback").text((a===q[2]?"Correct! ":"Not quite. ")+q[3]).css("color",a===q[2]?"#07864a":"#b33a3a");$("#next-question").prop("disabled",false);});
 $("#next-question").on("click",function(){if(!answered)return;let total=entries().length;if(idx===total-1){toast("Practice complete! Choose another topic or subject to continue.");idx=0;}else idx++;render();});
 $("#reset-quiz").on("click",()=>{idx=0;render();});
 if($("#question-text").length){fillTopics();render();}
});
